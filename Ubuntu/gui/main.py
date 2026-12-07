import datetime
import html
import json
import math
import os
from pathlib import Path
import subprocess
import sys
import threading
import time

from session import Session, InUse

if "--daily" in sys.argv:
    try:
        job = Session()
    except InUse:
        sys.exit(0)  # The open window runs the same scheduler.
    try:
        job.call("daily")
        job.call("resolve")
    finally:
        job.close()
    sys.exit(0)

import gi
gi.require_version("Gtk", "3.0")
from gi.repository import Gio, GLib, Gtk
from widget import Widget, options as widget_settings
from holdings import HoldingsSort, SORT_FIELDS
from updates import Updater

HERE = Path(__file__).resolve().parent


def read_labels(code):
    base = json.loads((HERE / "lang" / (code + ".json")).read_text(encoding="utf-8"))
    return base | json.loads((HERE / (code + ".json")).read_text(encoding="utf-8"))


def box(vertical=False, space=8):
    return Gtk.Box(orientation=Gtk.Orientation.VERTICAL if vertical else Gtk.Orientation.HORIZONTAL, spacing=space)


def button(text, fn):
    b = Gtk.Button.new_with_label(text)
    b.connect("clicked", lambda *_: fn())
    return b


def choice(items, active):
    c = Gtk.ComboBoxText()
    for key, label in items:
        c.append(key, label)
    c.set_active_id(active)
    return c


def stamp(ms):
    return datetime.datetime.fromtimestamp(ms / 1000).strftime("%Y-%m-%d %H:%M") if ms else "—"


def num(value, digits=8):
    if value is None:
        return "—"
    if digits is None:
        text = f"{value:.10g}"
    else:
        text = f"{value:,.{digits}f}".rstrip("0").rstrip(".") if digits else str(value)
    return text.translate(str.maketrans(",.", ".,")) if labels.get("lang") == "Italiano" else text


def dialog(owner, message, confirm=False):
    d = Gtk.MessageDialog(transient_for=owner, modal=True,
                          message_type=Gtk.MessageType.QUESTION if confirm else Gtk.MessageType.INFO,
                          buttons=Gtk.ButtonsType.YES_NO if confirm else Gtk.ButtonsType.OK, text=message)
    answer = d.run()
    d.destroy()
    return answer == Gtk.ResponseType.YES


class Table(Gtk.ScrolledWindow):
    def __init__(self, names, badges=()):
        super().__init__()
        self.set_policy(Gtk.PolicyType.AUTOMATIC, Gtk.PolicyType.AUTOMATIC)
        self.model = Gtk.ListStore(*([str] * len(names)))
        view = Gtk.TreeView(model=self.model)
        for i, name in enumerate(names):
            cell = Gtk.CellRendererText()
            col = Gtk.TreeViewColumn(name, cell, **({"markup":i} if i in badges else {"text":i}))
            col.set_resizable(True)
            col.set_max_width(580)
            view.append_column(col)
        self.add(view)

    def set_rows(self, rows):
        self.model.clear()
        for row in rows:
            self.model.append([str(v) if v is not None else "—" for v in row])


class Window(Gtk.Window):
    def __init__(self, session):
        super().__init__(title="Coin Again")
        self.set_default_size(1120, 670)
        self.set_border_width(14)
        self.session = session
        self.busy = False
        self.last_daily = self.last_resolve = 0
        self.last_quote = None
        self.quote_timer = None
        self.quote_read_at = ""
        self.quote_state = ""
        self.disposed = False
        self.updater = Updater(self, dialog)
        self.connect("destroy", self.stop_quotes)
        self.portfolio_widget = None
        self.portfolio_sort = HoldingsSort()
        self.editing_widget = False
        self.portal = None
        self.connect("delete-event", self.close)
        self.state = session.call("state")
        self.set_title("Coin Again " + self.state["version"])
        self.build()
        if session.recovered:
            GLib.idle_add(lambda: dialog(self, self.t("recovery")) and False)
        GLib.timeout_add_seconds(2, self.tick)

    def t(self, key):
        return labels.get(key, key)

    def build(self):
        global labels
        s = self.state
        labels = read_labels(s["language"])
        t = self.t
        if self.get_child():
            self.tabs.disconnect(self.page_handler)
            self.remove(self.get_child())
        root = box(True)
        self.add(root)
        self.tabs = Gtk.Notebook()
        root.pack_start(self.tabs, True, True, 0)
        self.note = Gtk.Label(xalign=0)
        self.note.set_line_wrap(True)
        root.pack_start(self.note, False, False, 0)
        pages = []
        for title in ("portfolio", "history", "forecasts", "settings", "log"):
            page = box(True)
            page.set_border_width(10)
            self.tabs.append_page(page, Gtk.Label(label=t(title)))
            pages.append(page)
        port, hist, fc, settings, log = pages

        cards = box()
        cards.set_homogeneous(True)
        port.pack_start(cards, False, False, 0)
        self.badges = {}
        for key in ("badgeQuoted", "badgeWallet", "badgeSpend", "badgeSale"):
            frame = Gtk.Frame(label=t(key))
            frame.set_tooltip_text(t(key + "Help"))
            value = Gtk.Label()
            value.set_margin_top(10)
            value.set_margin_bottom(10)
            frame.add(value)
            cards.pack_start(frame, True, True, 0)
            self.badges[key] = value

        top = box()
        port.pack_start(top, False, False, 1)
        self.src = choice([("csv", t("csv")), ("web", t("web"))], "csv" if s["showTokenCsv"] else "web")
        self.src.connect("changed", lambda c: self.run("source", self.changed, csv=c.get_active_id()=="csv"))
        top.pack_start(self.src, False, False, 0)
        for key, fn in [("offlineImport", self.import_csv), ("balance", self.open_web),
                        ("spotRefresh", lambda: self.run("quotes", self.prices))]:
            top.pack_start(button(t(key), fn), False, False, 0)
        top.pack_start(button(t("widgetOpen"), self.open_widget), False, False, 0)
        self.summary = Gtk.Label(xalign=0)
        self.summary.set_line_wrap(True)
        port.pack_start(self.summary, False, False, 0)
        headings = ("pair","forecastBadgeDay","forecastBadgeWeek","qty","spotPrice","spotValue","cost","waUnrealized","target","status")
        self.holdings = Table([t(k) for k in headings], badges=(1,2))
        self.sort_columns = {}
        for field, column in zip(headings, self.holdings.get_child().get_columns()):
            if field in SORT_FIELDS:
                self.sort_columns[field] = column
                column.set_clickable(True)
                column.connect("clicked", self.sort_holdings, field)
        port.pack_start(self.holdings, True, True, 0)

        hist.pack_start(button(t("reset"), self.reset), False, False, 0)
        self.history = Table([t(k) for k in ("date","side","asset","qty","fxOriginalValue","fxImportedValue","fxShownValue","description")])
        hist.pack_start(self.history, True, True, 0)

        fc.pack_start(Gtk.Label(label=t("forecastHelp"), xalign=0),False,False,0)
        forecast_tools = box()
        fc.pack_start(forecast_tools,False,False,0)
        privacy=Gtk.Label(label=t("fcPrivacy"),xalign=0)
        privacy.set_line_wrap(True)
        fc.pack_start(privacy,False,False,0)
        self.assets = choice([("*",t("fcAll"))], "*")
        forecast_tools.pack_start(self.assets,False,False,0)
        for key, fn in [("fcGenerate", self.generate), ("fcCheck", lambda:self.run("resolve",self.checked)),
                        ("fcConnect", lambda:self.run("connect",lambda data:self.note.set_text(t("fcConnected") if data["sharing"] else t("fcEligibility")))),
                        ("fcDisconnect", lambda:self.run("disconnect",lambda _:self.note.set_text(t("done"))))]:
            forecast_tools.pack_start(button(t(key),fn),False,False,0)
        self.score = Gtk.Label(xalign=0)
        fc.pack_start(self.score,False,False,0)
        self.predictions = Table([t(k) for k in ("fcIssued","pair","horizon","fcDirection","fcModel","fcStart","fcFinal","result")])
        fc.pack_start(self.predictions,True,True,0)
        self.logs = Table([t(k) for k in ("date","source","message")])
        log.pack_start(self.logs,True,True,0)
        scroll = Gtk.ScrolledWindow()
        settings.pack_start(scroll,True,True,0)
        form = Gtk.Grid(column_spacing=16,row_spacing=7)
        scroll.add(form)
        self.fields = {}
        def field(name, key, widget):
            row=len(self.fields)
            form.attach(Gtk.Label(label=t(key),xalign=0),0,row,1,1)
            form.attach(widget,1,row,1,1)
            self.fields[name]=widget

        def spin(name, key, lo, hi, step, value, digits=0):
            widget=Gtk.SpinButton.new_with_range(lo,hi,step)
            widget.set_digits(digits)
            widget.set_value(value)
            field(name,key,widget)

        def toggle(name,key,value):
            widget=Gtk.CheckButton()
            widget.set_active(value)
            field(name,key,widget)

        field("language","language",choice([("it","Italiano"),("en","English")],s["language"]))
        spin("interval","quoteInterval",5,3600,1,s["quoteIntervalSeconds"])
        spin("goal","goal",0,100000,0.1,s["goal"],2)
        spin("fee","waExitFee",0,99.99,0.01,s["exitFee"],2)
        toggle("lifetime","cycleMode",s["lifetime"])
        for key, heading, default in [("import","fxImport","fxPortal"),("display","fxDisplay","fxImported")]:
            codes = sorted({"EUR","USD","GBP","CAD","AUD","CHF",s[key]}-{""})
            field(key,heading,choice([("default",t(default))]+[(v,v) for v in codes],s[key] or "default"))
        field("provider","fcProvider",choice([("Local",t("fcLocal")),("ChatGPT","ChatGPT")],s["forecastProvider"] or "ChatGPT"))
        field("recipe","fcPrompt",choice([(k,t("fc"+k)) for k in ("balanced","trend","benchmark","custom")],s["forecastRecipe"]))
        prompt = Gtk.Entry()
        prompt.set_max_length(600)
        prompt.set_text(s["customForecastPrompt"])
        field("prompt","fccustom",prompt)
        if s["savedForecastPrompts"]:
            saved=choice([(v,v[:65]) for v in s["savedForecastPrompts"]],s["customForecastPrompt"])
            saved.connect("changed",lambda combo: prompt.set_text(combo.get_active_id() or ""))
            form.attach(saved,2,len(self.fields)-1,1,1)
        toggle("daily","dailyLinux",s["dailyEnabled"])
        spin("hour","dailyHour",0,23,1,s["dailyHour"])
        settings.pack_start(button(t("save"),self.save),False,False,0)
        self.update_button = button(t("updateChecking" if self.updater.folder else "updateCheck"),
                                    lambda: self.updater.check(manual=True))
        settings.pack_start(self.update_button, False, False, 0)
        self.page_handler=self.tabs.connect("switch-page",self.switched)
        settings.pack_start(button(t("widgetOptions"), self.widget_options), False, False, 0)
        settings.pack_start(button(t("widgetOpen"), self.open_widget), False, False, 0)
        self.paint(s)
        root.show_all()
        self.schedule_quotes()

    def open_widget(self):
        if self.portfolio_widget is None:
            self.portfolio_widget = Widget(self, num, stamp)
        self.portfolio_widget.show()
        self.portfolio_widget.present()
        self.schedule_quotes()

    def widget_options(self):
        try:
            widget_settings(self)
        except (OSError, RuntimeError) as exc:
            dialog(self.portfolio_widget or self, self.t("widgetSaveFailed") + " " + str(exc))
        finally:
            self.schedule_quotes()

    def run(self, action, callback, portal=None, **options):
        if self.busy:
            return
        self.busy=True
        if action=="quotes":
            self.quote_state="spotLoading"
            if self.portfolio_widget: self.portfolio_widget.paint_quote_status()
        self.tabs.set_sensitive(False)
        if self.portfolio_widget: self.portfolio_widget.set_busy(True)
        self.note.set_text(self.t("wait"))
        def work():
            try:
                data=self.session.call(action, portal.exchange if portal else None, **options)
                GLib.idle_add(finish,data,None)
            except Exception as exc:
                GLib.idle_add(finish,None,str(exc))
        def finish(data,error):
            self.busy=False
            self.tabs.set_sensitive(True)
            if self.portfolio_widget: self.portfolio_widget.set_busy(False)
            self.note.set_text("")
            if portal and not portal.closed:
                portal.destroy()
            if action=="quotes":
                self.last_quote=time.monotonic()
                self.quote_state="spotFailed" if error else ""
            if error:
                if action=="quotes":
                    self.paint(self.session.call("state"))
                self.note.set_text(self.t(error))
            else:
                callback(data)
            self.schedule_quotes()
            return False
        threading.Thread(target=work,daemon=True).start()

    def changed(self, _=None):
        self.last_quote=None
        self.state=self.session.call("state")
        self.build()

    def paint(self,s):
        self.state=s
        t=self.t
        current=self.assets.get_active_id()
        self.assets.remove_all()
        self.assets.append("*", t("fcAll"))
        for asset in s["assets"]:
            self.assets.append(asset,asset)
        self.assets.set_active_id(current if current in s["assets"] else "*")
        self.src.set_active_id("csv" if s["showTokenCsv"] else "web")
        def money(x,g,sign=False):
            return ("+" if sign and x is not None and x>0 else "")+num(x,2)+" "+g["currency"]
        for key, prop in [("badgeQuoted","value"),("badgeSpend","spend"),("badgeSale","gain")]:
            lines=[]
            for g in s["totals"]:
                v=g[prop]
                text=money(v,g,prop=="gain")
                colour="#158553" if v and v>0 else "#bc3b3b" if v and v<0 else None
                if colour and prop=="gain":
                    text=f'<span foreground="{colour}">{text}</span>'
                if prop=="value":
                    text+="\n<small>"+t("badgeCoverage").format(g["priced"],g["count"])+"</small>"
                lines.append(text)
            self.badges[key].set_markup("\n".join(lines) or "—")
        w=s["wallet"]
        self.badges["badgeWallet"].set_text((money(w["total"],w)+"\n"+stamp(w["at"])) if w else t("badgeWalletMissing"))
        self.summary.set_text(t("sourceCount").format(s["entries"],s["pending"]) if s["entries"] else t("welcome"))
        self.paint_holdings()
        if self.portfolio_widget is not None:
            self.portfolio_widget.paint()

    def sort_holdings(self, column, field):
        self.portfolio_sort.select(field)
        self.paint_holdings()

    def paint_holdings(self):
        t = self.t
        order = self.portfolio_sort
        for field, column in self.sort_columns.items():
            column.set_sort_indicator(field == order.field)
            if field == order.field:
                column.set_sort_order(Gtk.SortType.DESCENDING if order.descending else Gtk.SortType.ASCENDING)

        def badge(f):
            if not f:
                return "—"
            colour={"UP":"#287145","DOWN":"#a33737","MIXED":"#686256"}[f["direction"]]
            label=html.escape(t("forecastBadge"+f["direction"]))
            return f'<span background="{colour}" foreground="white"> {label} </span>\n<small>{stamp(f["issued"])}</small>'
        self.holdings.set_rows([[r["asset"]+"/"+r["currency"],badge(r["day"]),badge(r["week"]),
                                 *[num(r[k]) for k in ("quantity","price","value","cost","gain","target")],
                                 t(r["state"])] for r in order.order(self.state["rows"])])

    def switched(self, _, page, index):
        GLib.idle_add(self.schedule_quotes)
        if index==1:
            self.run("history",lambda rows:self.history.set_rows([[r["date"],self.t({"BUY":"buy","SELL":"sell","REWARD":"txReward","AIRDROP":"terraIncome","LOCK":"txStake","UNLOCK":"txUnstake","SWAP_IN":"txSwap","SWAP_OUT":"txSwap","ADJUST":"tokenAdjustment"}.get(r["kind"],"waPending")),r["asset"],num(r["qty"]),
                     *[num(r[k]["amount"])+" "+r[k]["currency"] if r[k] else "—" for k in ("original","imported","shown")],r["description"]] for r in rows]))
        elif index==2:
            self.load_predictions()
        elif index==4:
            def logs(rows):
                def msg(r):
                    try:
                        return self.t(r["kind"]).format(*r["values"])
                    except (ValueError,IndexError):
                        return " · ".join([r["kind"],*r["values"]])
                self.logs.set_rows([[stamp(r["time"]),r["source"],msg(r)] for r in rows])
            self.run("log",logs)

    def prices(self,data):
        self.quote_read_at=datetime.datetime.now().strftime("%H:%M:%S")
        self.paint(data)
        self.note.set_text(self.t("quoteTimeLinux").format(datetime.datetime.now().strftime("%H:%M:%S")))

    def stop_quotes(self, *_):
        self.disposed = True
        self.updater.close()
        if self.quote_timer is not None:
            GLib.source_remove(self.quote_timer)
            self.quote_timer = None

    def schedule_quotes(self):
        if self.quote_timer is not None:
            GLib.source_remove(self.quote_timer)
            self.quote_timer = None
        if self.disposed or self.busy or self.editing_widget:
            return False
        if self.tabs.get_current_page()!=0 and self.portfolio_widget is None:
            return False
        if not any(r["quantity"]!=0 for r in self.state["rows"]):
            return False
        interval=self.state["quoteIntervalSeconds"]
        delay=0 if self.last_quote is None else self.last_quote+interval-time.monotonic()
        self.quote_timer=GLib.timeout_add(max(1,math.ceil(delay*1000)),self.quote_due)
        return False

    def quote_due(self):
        self.quote_timer=None
        if not self.disposed and not self.busy and not self.editing_widget and (self.tabs.get_current_page()==0 or self.portfolio_widget is not None):
            self.run("quotes",self.prices)
        return False

    def tick(self):
        if self.busy or self.editing_widget:
            return True
        now=time.monotonic()
        if self.state["dailyEnabled"] and now-self.last_daily>=60:
            self.last_daily=now
            self.run("daily",lambda _:self.paint(self.session.call("state")))
        elif now-self.last_resolve>=900:
            self.last_resolve=now
            self.run("resolve",self.checked)
        return True

    def checked(self,_):
        if self.tabs.get_current_page()==2:
            self.load_predictions()

    def load_predictions(self):
        def show(rows):
            self.score.set_text(self.t("score").format(sum(r["correct"] is True for r in rows),
                sum(r["correct"] is not None for r in rows),sum(r["direction"]=="MIXED" for r in rows)))
            self.predictions.set_rows([[stamp(r["issued"]),r["pair"],r["horizon"],self.t("forecastBadge"+r["direction"]),
                r["model"],num(r["start"]),num(r["actual"]),self.t("fcAbstain" if r["direction"]=="MIXED" else
                "fcPending" if r["correct"] is None else "fcHit" if r["correct"] else "fcMiss")] for r in rows])
        self.run("forecasts",show)

    def generate(self):
        def saved(d):
            self.paint(self.session.call("state"))
            dialog(self,self.t("saved").format(d["count"])+("\n"+"\n".join(d["failures"]) if d["failures"] else ""))
            self.load_predictions()
        selected=self.assets.get_active_id()
        self.run("forecast",saved,asset="" if selected=="*" else selected)

    def import_csv(self):
        dlg=Gtk.FileChooserDialog(title=self.t("offlineImport"),transient_for=self,action=Gtk.FileChooserAction.OPEN)
        dlg.add_buttons(Gtk.STOCK_CANCEL,Gtk.ResponseType.CANCEL,Gtk.STOCK_OPEN,Gtk.ResponseType.OK)
        ok=dlg.run()==Gtk.ResponseType.OK
        path=dlg.get_filename()
        dlg.destroy()
        if ok:
            def imported(n):
                self.changed()
                self.note.set_text(self.t("tokenImported").format(n,self.state["entries"]))
            self.run("import",imported,path=path)

    def reset(self):
        if dialog(self,self.t("confirmReset"),True):
            self.run("reset",self.changed)

    def open_web(self, wallet_only=False):
        if self.busy:
            return
        try:
            from portal import Portal
        except (ValueError,ImportError):
            dialog(self,self.t("missingWeb"))
            return
        self.portal=Portal(self,self.t)
        def done(d):
            self.changed()
            self.note.set_text(self.t("portalEnd").format(self.t(d["key"]),d["pages"],d["added"]))
        self.run("portal",done,portal=self.portal,walletOnly=wallet_only)

    def save(self):
        values={}
        for name,w in self.fields.items():
            if isinstance(w,Gtk.SpinButton):
                values[name]=w.get_value() if name in ("fee","goal") else w.get_value_as_int()
            elif isinstance(w,Gtk.CheckButton):
                values[name]=w.get_active()
            elif isinstance(w,Gtk.ComboBoxText):
                value=w.get_active_id()
                values[name]="" if value=="default" else value
            else:
                values[name]=w.get_text()
        if values["daily"] and values["provider"]=="ChatGPT" and not dialog(self,self.t("autoCloud"),True):
            return
        def applied(_):
            op="enable" if values["daily"] else "disable"
            r=subprocess.run(["systemctl","--user",op,"--now","coin-again.timer"],capture_output=True)
            self.changed()
            self.note.set_text(self.t("systemdError") if r.returncode else self.t("done"))
        self.run("settings",applied,**values)

    def close(self,*_):
        if self.busy:
            if self.portal and not self.portal.closed:
                self.portal.destroy()
            return True
        if self.portfolio_widget is not None:
            self.hide()
            return True
        self.session.close()
        if self.get_application():
            self.get_application().quit()
        else:
            Gtk.main_quit()
        return False


labels=read_labels("it" if os.environ.get("LANG","").startswith("it") else "en")
if __name__=="__main__":
    app = Gtk.Application(application_id="io.github.kendertas.CoinAgain", flags=Gio.ApplicationFlags.HANDLES_COMMAND_LINE)
    app.add_main_option("widget", 0, GLib.OptionFlags.NONE, GLib.OptionArg.NONE, labels["widgetOpen"], None)
    window = None

    def launch(application, command):
        global window
        if window is None:
            try:
                window = Window(Session())
                application.add_window(window)
            except Exception as failure:
                dialog(None, labels.get(str(failure), str(failure)))
                return 1
        if command.get_options_dict().contains("widget") or "--widget" in command.get_arguments():
            window.open_widget()
        else:
            window.present()
        window.updater.check()
        return 0

    app.connect("command-line", launch)
    sys.exit(app.run(sys.argv))
