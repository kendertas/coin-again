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
from gi.repository import GLib, Gtk
import time

class DemoSession:
    recovered=False
    def __init__(self, process):
        self.process=process
    def call(self,action,**kw):
        return self.process.call(action,**kw)

assert portal.trusted("https://web.crypto.com/")
assert not portal.trusted("https://web.crypto.com.example.org/")
with tempfile.TemporaryDirectory() as folder:
    from widget import set_startup, startup_file
    os.environ["XDG_CONFIG_HOME"]=folder
    set_startup(True)
    assert "--widget" in startup_file().read_text()
    set_startup(False)
    assert not startup_file().exists()
    service=Engine(folder,base64.b64encode(os.urandom(32)).decode())
    try:
        assert service.start["ok"]
        window=main.Window(DemoSession(service))
        assert window.get_title()=="Coin Again "+service.call("state")["version"]
        assert window.tabs.get_current_page()==0
        assert window.tabs.get_n_pages()==5
        assert window.badges["badgeQuoted"].get_text()=="—"
        window.open_widget()
        assert window.portfolio_widget.get_visible()
        assert abs(window.portfolio_widget.get_opacity()-0.96)<0.01
        assert window.badges["badgeQuoted"].get_text()=="—"
        widget=window.portfolio_widget
        window.editing_widget=True
        state=window.state
        state["rows"]=[
            dict(asset=asset,currency="EUR",quantity=qty,price=price,gain=gain,day=None,week=None,
                 change=None,value=None,cost=None,target=None,state="spotMissing")
            for asset,qty,price,gain in (("C",10,0.2,-4),("A",2,12,None),("B",3,None,7))]
        window.paint(state)
        def table_markets():
            return [row[0].split("/")[0] for row in window.holdings.model]
        def widget_markets():
            return [card.get_children()[0].get_text().split("/")[0] for card in widget.body.get_children()]
        assert widget_markets()==["A","B","C"]
        for field, asc, desc in (("pair","ABC","CBA"),("qty","ABC","CBA"),
                                 ("spotPrice","CAB","ACB"),("waUnrealized","CBA","BCA")):
            window.sort_columns[field].clicked()
            assert table_markets()==list(asc)
            window.sort_columns[field].clicked()
            assert table_markets()==list(desc)
        assert widget_markets()==["A","B","C"]
        widget.sort_buttons["spotPrice"].clicked()
        assert widget_markets()==["C","A","B"]
        widget.sort_buttons["spotPrice"].clicked()
        assert widget_markets()==["A","C","B"]
        state["rows"][0]["price"]=20
        window.paint(state)
        assert widget_markets()==["C","A","B"] and table_markets()==["B","C","A"]
        widget.sort_buttons["pair"].clicked()
        state["rows"]=[dict(asset=f"TEST{i}",currency="EUR",quantity=1,price=0.000000000123 if i==0 else None,
                            change=2,day=None,week=None,gain=None) for i in range(8)]
        widget.paint()
        cards=widget.body.get_children()
        assert len(cards)==8 and widget.badge_grid.get_parent()==widget.root and widget.footer.get_parent()==widget.root
        first=cards[0].get_children()[0].get_text()
        assert main.num(state["rows"][0]["price"],None)+" EUR" in first and "Δ" in first
        height=widget.scroll.get_size_request().height
        width=widget.body.get_allocated_width()
        if width<=1:
            width=widget.get_default_size().width-2*widget.get_border_width()-18
        expected=sum(c.get_preferred_height_for_width(width)[1] for c in cards[:5])+4*widget.body.get_spacing()
        # With enough desktop space the viewport must fit exactly five cards.
        # On a small work area it must leave the fixed header and footer visible.
        work_height=widget.get_display().get_monitor_at_window(widget.get_window()).get_workarea().height
        fixed=[c for c in widget.root.get_children() if c!=widget.scroll and c.get_visible()]
        overhead=sum(c.get_preferred_height_for_width(width)[1] for c in fixed)
        overhead+=len(fixed)*widget.root.get_spacing()+2*widget.get_border_width()+4
        assert height==min(expected,work_height-overhead) and height>0, (height,expected,work_height,overhead,width)
        state["widget"]["visibleRows"]=2
        state["widget"]["hiddenFields"]=["spotPrice"]
        widget.paint()
        first=widget.body.get_children()[0].get_children()[0].get_text()
        assert main.num(state["rows"][0]["price"],None)+" EUR" not in first and "Δ" in first
        assert widget.scroll.get_size_request().height<height
        from unittest.mock import patch
        from types import SimpleNamespace
        event=SimpleNamespace(button=1,x_root=440,y_root=300,time=42)
        with patch.object(main.Widget,"begin_resize_drag") as drag:
            assert widget.resize_corner(widget.resize_handle,event) and drag.call_count==1
        assert widget.get_resizable() and widget.scroll.get_size_request().height==-1
        widget.paint()
        assert widget.scroll.get_size_request().height==-1
        heading=widget.body.get_children()[0].get_children()[0]
        assert heading.get_line_wrap() and widget.footer.get_parent()==widget.root
        state["widget"]["visibleRows"]=3
        widget.paint()
        assert not widget.manual_size and widget.scroll.get_size_request().height>0
        window.editing_widget=False
        window.tabs.set_current_page(3)
        window.hide()
        calls=[]
        run=window.run
        window.run=lambda action, callback: calls.append(action)
        window.state["quoteIntervalSeconds"]=5
        window.state["rows"]=[{"quantity":1}]
        window.last_quote=time.monotonic()
        window.schedule_quotes()
        context=GLib.MainContext.default()
        source=context.find_source_by_id(window.quote_timer)
        assert 4_000_000 < source.get_ready_time()-GLib.get_monotonic_time() <= 5_100_000
        # Simulate the end of the same interval without a network request.
        window.last_quote-=5
        window.schedule_quotes()
        limit=time.monotonic()+1
        while "quotes" not in calls and time.monotonic()<limit:
            context.iteration(False)
            time.sleep(.005)
        assert calls.count("quotes")==1 and not window.get_visible()
        window.run=run
        window.state["rows"]=[]
        window.portfolio_widget.paint_quote_status()
        assert "5" in window.portfolio_widget.quote_status.get_text()
        window.show()
        window.portfolio_widget.close()
        while Gtk.events_pending():
            Gtk.main_iteration_do(False)
        assert window.portfolio_widget is None
        window.build()
        window.destroy()
    finally:
        service.close()
print("GTK portfolio and WebKitGTK bindings OK.")
