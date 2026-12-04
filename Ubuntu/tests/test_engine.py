"""Offline release checks. Uses synthetic transactions and a temporary encrypted wallet."""
import base64
import csv
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
import unittest

DLL = Path(sys.argv.pop(1)).resolve()
DOTNET = os.environ.get("TEST_DOTNET") or "dotnet"
COLS = ["Timestamp (UTC)", "Transaction Description", "Currency", "Amount", "To Currency", "To Amount",
        "Native Currency", "Native Amount", "Native Amount (in USD)", "Transaction Kind", "Transaction Hash"]


class Engine:
    def __init__(self, path, key):
        self.p = subprocess.Popen([DOTNET, str(DLL), str(path)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                  text=True, encoding="utf-8")
        self.p.stdin.write(key+"\n")
        self.p.stdin.flush()
        self.start = json.loads(self.p.stdout.readline())

    def call(self, action, **opts):
        self.p.stdin.write(json.dumps(dict(action=action, **opts))+"\n")
        self.p.stdin.flush()
        reply=json.loads(self.p.stdout.readline())
        if not reply["ok"]:
            raise ValueError(reply["error"])
        return reply["data"]

    def close(self):
        self.p.stdin.close()
        self.p.wait(timeout=10)
        self.p.stdout.close()


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.folder=Path(self.temp.name)
        self.key=base64.b64encode(secrets.token_bytes(32)).decode()
        self.engine=self.open(self.key)
        self.path=self.folder/"Token.csv"
        with self.path.open("w",newline="",encoding="utf-8") as file:
            csv.writer(file).writerows([COLS,
                ["2024-07-05 10:00:02","Bought ETC","ETC","2","","","EUR","50","55","crypto_purchase",""],
                ["2024-07-06 10:00:02","Reward","ETC","0.1","","","EUR","2","2.2","crypto_earn_interest_paid",""],
                ["2024-07-07 10:00:02","Sold ETC","ETC","-1","EUR","35","EUR","35","38","crypto_viban_exchange",""]])

    def open(self,key):
        e=Engine(self.folder,key)
        self.addCleanup(lambda: e.close() if not e.p.stdin.closed else None)
        return e

    def test_import_and_portfolio(self):
        self.assertEqual(self.engine.call("state")["rows"],[])
        self.assertEqual(self.engine.call("import",path=str(self.path)),3)
        self.assertEqual(self.engine.call("import",path=str(self.path)),0)
        state=self.engine.call("state")
        self.assertEqual(state["rows"][0]["quantity"],1.1)
        self.assertEqual(state["totals"][0]["spend"],15)
        self.assertIsNone(state["totals"][0]["gain"])
        self.assertIsNotNone(state["rows"][0]["target"])
        self.assertEqual(len(self.engine.call("history")),3)
        self.engine.call("source",csv=False)
        self.assertEqual(self.engine.call("history"),[])
        self.engine.call("reset")
        self.engine.call("source",csv=True)
        self.assertEqual(len(self.engine.call("history")),3)

    def test_widget_filters_only_change_preferences(self):
        self.engine.call("import",path=str(self.path))
        original=self.engine.call("state")
        self.assertEqual(original["widget"], {"visibleRows":5, "opacity":96, "hiddenFields":[], "hiddenAssets":[]})
        cfg=dict(opacity=67,visibleRows=2,hiddenFields=["qty","spotPrice"],hiddenAssets=["ETC"])
        self.engine.call("widgetSettings",**cfg)
        self.engine.close()
        self.engine=self.open(self.key)
        saved=self.engine.call("state")
        self.assertEqual(saved["widget"],cfg)
        self.assertEqual(original["totals"],saved["totals"])
        self.assertEqual(saved["rows"][0]["asset"],"ETC")

    def test_encrypted_restore(self):
        self.engine.call("import",path=str(self.path))
        self.engine.close()
        archive=self.folder/"account.bin"
        backup=self.folder/"account.bin.bak"
        self.assertTrue(archive.read_bytes().startswith(b"CAG1"))
        self.assertNotIn(b"crypto_purchase",archive.read_bytes())
        wrong=self.open(base64.b64encode(secrets.token_bytes(32)).decode())
        self.assertFalse(wrong.start["ok"])
        wrong.close()
        archive.write_bytes(b"damaged")
        self.assertTrue(backup.exists())
        recovered=self.open(self.key)
        self.assertTrue(recovered.start["recovered"])
        self.assertEqual(recovered.call("state")["entries"],3)

    def test_settings_and_forecasts(self):
        self.engine.call("settings",language="it",interval=60,goal=15,fee=1,**{"import":"","display":""},
                         lifetime=True,provider="Local",recipe="custom",prompt="Trend",daily=False,hour=11)
        state=self.engine.call("state")
        self.assertEqual((state["language"],state["exitFee"],state["dailyHour"]),("it",1,11))
        self.assertEqual(self.engine.call("forecasts"),[])
        self.assertEqual(self.engine.call("daily"),0)

    def test_widget_wallet_refresh_preserves_csv(self):
        self.engine.call("import",path=str(self.path))
        stream=self.engine.p
        stream.stdin.write('{"action":"portal","walletOnly":true}\n')
        stream.stdin.flush()
        for _ in range(5):
            msg=json.loads(stream.stdout.readline())
            if "progress" in msg:
                continue
            if "evaluate" not in msg:
                self.assertTrue(msg["ok"], msg)
                break
            result={"label":"Crypto Wallet", "amount":"250 EUR", "locale":"en", "holdings":[]}
            stream.stdin.write(json.dumps({"result":result,"closed":False})+"\n")
            stream.stdin.flush()
        else:
            self.fail("Wallet-only capture did not finish")
        state=self.engine.call("state")
        self.assertEqual(state["wallet"]["total"],250)
        self.assertTrue(state["showTokenCsv"])
        self.assertEqual(state["entries"],3)

    def test_web_wallet_and_history(self):
        def scan():
            stream=self.engine.p
            stream.stdin.write('{"action":"portal"}\n')
            stream.stdin.flush()
            wallet_read=False
            while True:
                message=json.loads(stream.stdout.readline())
                if "progress" in message:
                    continue
                if "evaluate" not in message:
                    self.assertTrue(message["ok"],message)
                    return message["data"]
                script=message["evaluate"]
                if script.lstrip().startswith("(command"):
                    result={"state":"history" if wallet_read else "outside","action":"end" if wallet_read else "","marker":"1"}
                elif script.lstrip().startswith("((options"):
                    result={"status":"webRows","tables":[{"columns":["Transaction ID","Date","Type","Amount","Total"],
                        "rows":[["A1","2024-07-05","Bought Bitcoin","2 BTC","120 EUR"]]}],"history":True,"locale":"en"}
                else:
                    wallet_read=True
                    result={"label":"Total balance","amount":"420 EUR","locale":"en","holdings":[],"portalCurrency":"EUR"}
                stream.stdin.write(json.dumps({"result":result,"closed":False})+"\n")
                stream.stdin.flush()
        self.assertEqual(scan()["added"],1)
        self.assertEqual(scan()["added"],0)
        state=self.engine.call("state")
        self.assertEqual(state["wallet"]["total"],420)
        self.assertEqual(state["rows"][0]["asset"],"BTC")
        self.assertEqual(state["totals"][0]["spend"],120)

    def test_translation_files(self):
        gui=DLL.parent/"gui"
        labels=lambda file:json.loads(file.read_text(encoding="utf-8"))
        self.assertEqual(labels(gui/"en.json").keys(),labels(gui/"it.json").keys())
        self.assertEqual(labels(gui/"lang"/"en.json").keys(),labels(gui/"lang"/"it.json").keys())


if __name__=="__main__":
    unittest.main()
