import json
import threading
from urllib.parse import urlsplit

import gi
gi.require_version("Gtk", "3.0")
gi.require_version("WebKit2", "4.1")
from gi.repository import GLib, Gtk, WebKit2


def trusted(url, login=False):
    try:
        p = urlsplit(url or "")
        return (p.scheme == "https" and p.port in (None, 443) and p.username is None and p.password is None
                and (p.hostname == "web.crypto.com" or login and
                     (p.hostname == "crypto.com" or (p.hostname or "").endswith(".crypto.com"))))
    except ValueError:
        return False


class Portal(Gtk.Window):
    def __init__(self, parent, tr):
        super().__init__(title="Coin Again · Crypto.com Web", transient_for=parent)
        self.set_default_size(1024, 720)
        self.tr, self.closed, self.generation = tr, False, 0
        self.pending = None
        self.connect("destroy", self.on_close)
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=4)
        self.add(box)
        self.note = Gtk.Label(label=tr("syncWait"))
        self.address = Gtk.Label()
        box.pack_start(self.address, False, False, 2)
        box.pack_start(self.note, False, False, 2)
        self.web = WebKit2.WebView.new_with_context(WebKit2.WebContext.new_ephemeral())
        self.web.connect("decide-policy", self.policy)
        self.web.connect("load-changed", self.loaded)
        self.web.connect("permission-request", self.deny)
        self.web.connect("create", lambda *_: None)
        box.pack_start(self.web, True, True, 0)
        self.show_all()
        self.web.load_uri("https://web.crypto.com/")

    def policy(self, view, decision, kind):
        if kind in (WebKit2.PolicyDecisionType.NAVIGATION_ACTION, WebKit2.PolicyDecisionType.NEW_WINDOW_ACTION):
            uri = decision.get_navigation_action().get_request().get_uri()
            if not trusted(uri, login=True) or kind == WebKit2.PolicyDecisionType.NEW_WINDOW_ACTION:
                decision.ignore()
                return True
        return False

    def deny(self, view, request):
        request.deny()
        return True

    def loaded(self, view, event):
        if event == WebKit2.LoadEvent.STARTED:
            self.generation += 1
        self.address.set_text(urlsplit(view.get_uri() or "").hostname or "")

    def on_close(self, *_):
        self.closed = True
        if self.pending:
            self.pending()

    def exchange(self, message):
        if "progress" in message:
            GLib.idle_add(self.status, message["progress"])
            return
        ready = threading.Event()
        reply = {"result": None, "closed": False}

        def start():
            if self.closed:
                reply["closed"] = True
                ready.set()
                return False
            if not trusted(self.web.get_uri()):
                ready.set()
                return False
            version = self.generation

            def stop():
                reply["closed"] = True
                ready.set()

            def finished(view, task, _):
                try:
                    value = view.evaluate_javascript_finish(task)
                    if not self.closed and self.generation == version and trusted(view.get_uri()):
                        reply["result"] = json.loads(value.to_json(0) or "null")
                except (GLib.Error, ValueError):
                    pass
                finally:
                    self.pending = None
                    ready.set()

            self.pending = stop
            script = 'location.origin === "https://web.crypto.com" ? (' + message["evaluate"].strip().rstrip(";") + ') : null'
            self.web.evaluate_javascript(script, -1, None, None, None, finished, None)
            return False

        GLib.idle_add(start)
        ready.wait()
        return reply

    def status(self, key):
        if not self.closed:
            self.note.set_text(self.tr(key))
        return False
