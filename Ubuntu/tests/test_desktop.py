"""Run on Ubuntu Desktop after building. Uses a new synthetic wallet and no network."""
import base64
import os
from pathlib import Path
import sys
import tempfile

sys.path.insert(0,str(Path(__file__).parent))
from test_engine import DLL, Engine
sys.path.insert(0,str(DLL.parent/"gui"))
import main
import portal
from gi.repository import Gtk

class DemoSession:
    recovered=False
    def __init__(self, process):
        self.process=process
    def call(self,action,**kw):
        return self.process.call(action,**kw)

assert portal.trusted("https://web.crypto.com/")
assert not portal.trusted("https://web.crypto.com.example.org/")
with tempfile.TemporaryDirectory() as folder:
    service=Engine(folder,base64.b64encode(os.urandom(32)).decode())
    try:
        assert service.start["ok"]
        window=main.Window(DemoSession(service))
        assert window.get_title()=="Coin Again "+service.call("state")["version"]
        assert window.tabs.get_current_page()==0
        assert window.tabs.get_n_pages()==5
        assert window.badges["badgeQuoted"].get_text()=="—"
        window.build()
        window.destroy()
    finally:
        service.close()
print("GTK portfolio and WebKitGTK bindings OK.")
