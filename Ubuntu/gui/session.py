import base64
import fcntl
import json
import os
from pathlib import Path
import secrets
import subprocess

APP = Path(__file__).resolve().parents[1]
DATA = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local/share") / "coin-again" / "wallet"
ATTRIBUTES = ["application", "coin-again", "purpose", "wallet-v1"]


class InUse(RuntimeError):
    pass


class Session:
    def __init__(self):
        os.umask(0o077)
        DATA.mkdir(parents=True, exist_ok=True, mode=0o700)
        self.guard = (DATA / ".session.lock").open("a")
        try:
            fcntl.flock(self.guard, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError as exc:
            raise InUse("inUse") from exc
        tool = "/usr/bin/secret-tool"
        get = subprocess.run([tool, "lookup", *ATTRIBUTES], capture_output=True)
        if get.returncode:
            if get.stderr.strip() or get.returncode != 1 or any((DATA / name).exists() for name in ("account.bin", "account.bin.bak")):
                raise RuntimeError("keyMissing")
            key = base64.b64encode(secrets.token_bytes(32))
            put = subprocess.run([tool, "store", "--label=Coin Again", *ATTRIBUTES], input=key, capture_output=True)
            if put.returncode:
                raise RuntimeError("keyMissing")
        else:
            key = get.stdout.strip()
        if len(base64.b64decode(key, validate=True)) != 32:
            raise RuntimeError("keyMissing")
        self.proc = subprocess.Popen(["dotnet", str(APP / "CoinAgain.Ubuntu.dll"), str(DATA)],
                                     stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8")
        self.proc.stdin.write(key.decode("ascii") + "\n")
        self.proc.stdin.flush()
        self.recovered = self.read().get("recovered", False)

    def read(self):
        line = self.proc.stdout.readline()
        if not line:
            raise RuntimeError("engineStopped")
        reply = json.loads(line)
        if reply.get("ok") is False:
            raise RuntimeError(reply["error"])
        return reply

    def send(self, value):
        self.proc.stdin.write(json.dumps(value, ensure_ascii=False) + "\n")
        self.proc.stdin.flush()

    def call(self, action, callback=None, **options):
        self.send(dict(action=action, **options))
        while True:
            result = self.read()
            if "evaluate" in result:
                self.send(callback(result))
            elif "progress" in result:
                callback(result)
            else:
                return result["data"]

    def close(self):
        self.proc.stdin.close()
        try:
            self.proc.wait(timeout=2)
        except subprocess.TimeoutExpired:
            self.proc.terminate()
            self.proc.wait()
        self.guard.close()
