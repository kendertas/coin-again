import html
import os
from pathlib import Path
import tempfile

from gi.repository import Gdk, Gtk, Pango
from holdings import HoldingsSort, SORT_FIELDS

BADGES = ("badgeQuoted", "badgeWallet", "badgeSpend", "badgeSale")
FIELDS = ("widgetMarket", "forecastBadgeDay", "forecastBadgeWeek", "qty", "spotPrice", "widgetChange", "waUnrealized")


def startup_file():
    return Path(os.environ.get("XDG_CONFIG_HOME") or Path.home() / ".config") / "autostart/coin-again-widget.desktop"


def set_startup(enabled):
    path = startup_file()
    if not enabled:
        path.unlink(missing_ok=True)
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    arg = str(Path(__file__).with_name("main.py").resolve())
    for char in ('\\', '"', '$', chr(96)):
        arg = arg.replace(char, '\\' + char)
    arg = arg.replace('%', '%%').replace('\\', '\\\\')
    data = '[Desktop Entry]\nType=Application\nName=Coin Again Widget\nExec=/usr/bin/python3 "' + arg + '" --widget\nTerminal=false\n'
    with tempfile.NamedTemporaryFile(dir=path.parent, mode="w", encoding="utf-8", delete=False) as out:
        out.write(data)
    try:
        os.replace(out.name, path)
    finally:
        Path(out.name).unlink(missing_ok=True)


class Widget(Gtk.Window):
    def __init__(self, owner, num, stamp):
        super().__init__(title="Coin Again")
        self.owner, self.num, self.stamp = owner, num, stamp
        self.set_decorated(False)
        self.set_default_size(440, -1)
        self.set_resizable(True)
        self.manual_size = False
        self.row_limit = None
        self.set_skip_taskbar_hint(True)
        self.css = Gtk.CssProvider()
        self.css.load_from_data(b"""
          #coin-widget { background: #191a22; color: #f3f1f8; border: 1px solid #4a4659; border-radius: 12px; }
          #coin-widget .tile { background: #272632; border-radius: 8px; padding: 7px; }
          #coin-widget label { color: #f3f1f8; }
          #coin-widget button { background: #363442; color: #f3f1f8; border: none; padding: 4px 8px; }
        """)
        Gtk.StyleContext.add_provider_for_screen(self.get_screen(), self.css, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.set_name("coin-widget")
        self.set_border_width(10)
        self.connect("delete-event", self.closed)
        self.root = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        self.add(self.root)
        self.header = Gtk.Box(spacing=4)
        self.root.pack_start(self.header, False, False, 0)
        drag = Gtk.EventBox()
        brand = Gtk.Label(xalign=0)
        brand.set_markup('<span foreground="#b6a2ff" size="large"><b>↗</b></span>   <b>Coin Again</b>')
        drag.add(brand)
        drag.connect("button-press-event", self.drag)
        self.header.pack_start(drag, True, True, 0)
        self.actions = []
        self.action(self.header, "widgetPortfolio", lambda: self.open(), "↗")
        self.action(self.header, "widgetOptions", owner.widget_options, "⚙")
        self.action(self.header, "widgetClose", self.close, "×")
        self.badge_grid = Gtk.Grid(column_spacing=4, row_spacing=4, column_homogeneous=True)
        self.root.pack_start(self.badge_grid, False, False, 0)
        self.order = HoldingsSort("pair")
        self.sort_bar = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, min_children_per_line=1,
                                    max_children_per_line=4)
        self.sort_buttons = {}
        for field in SORT_FIELDS:
            button = Gtk.Button()
            button.connect("clicked", self.sort_rows, field)
            self.sort_bar.add(button)
            self.sort_buttons[field] = button
        self.root.pack_start(self.sort_bar, False, False, 0)
        self.scroll = Gtk.ScrolledWindow()
        self.scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        self.root.pack_start(self.scroll, True, True, 0)
        self.body = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=4)
        self.scroll.add(self.body)
        self.quote_status = Gtk.Label(xalign=0)
        self.quote_status.set_line_wrap(True)
        self.root.pack_start(self.quote_status, False, False, 0)
        self.footer = Gtk.Box(spacing=4)
        self.root.pack_start(self.footer, False, False, 0)
        self.action(self.footer, "widgetWallet", lambda: self.open(lambda: owner.open_web(True)))
        self.action(self.footer, "widgetImport", lambda: self.open(owner.import_csv))
        self.resize_handle = Gtk.EventBox()
        self.resize_handle.set_size_request(24, 24)
        self.resize_handle.add(Gtk.Label(label="◢"))
        self.resize_handle.connect("button-press-event", self.resize_corner)
        self.resize_handle.connect("realize", lambda handle: handle.get_window().set_cursor(
            Gdk.Cursor.new_from_name(self.get_display(), "se-resize")))
        self.footer.pack_end(self.resize_handle, False, False, 0)
        self.paint()
        self.connect("destroy", lambda *_: Gtk.StyleContext.remove_provider_for_screen(self.get_screen(), self.css))

    def set_busy(self, busy):
        for b, key, _ in self.actions:
            if key in ("widgetWallet", "widgetImport", "widgetOptions"):
                b.set_sensitive(not busy)

    def sort_rows(self, button, field):
        self.order.select(field)
        self.paint()
        self.scroll.get_vadjustment().set_value(0)

    def resize_corner(self, _, event):
        if event.button != 1:
            return False
        self.manual_size = True
        self.scroll.set_size_request(-1, -1)
        self.begin_resize_drag(Gdk.WindowEdge.SOUTH_EAST, event.button, int(event.x_root), int(event.y_root), event.time)
        return True

    def drag(self, _, event):
        if event.button == 1:
            self.begin_move_drag(1, int(event.x_root), int(event.y_root), event.time)
        return True

    def action(self, box, key, fn, symbol=None):
        b = Gtk.Button()
        b.connect("clicked", lambda *_: fn())
        box.pack_start(b, False, False, 0)
        self.actions.append((b, key, symbol))

    def open(self, fn=None):
        self.owner.present()
        self.owner.tabs.set_current_page(0)
        if fn and not self.owner.busy:
            fn()

    def closed(self, *_):
        if not self.owner.get_visible() and self.owner.busy:
            self.owner.present()
        self.owner.portfolio_widget = None
        if not self.owner.get_visible():
            self.owner.close()
        return False

    def paint_quote_status(self):
        owner = self.owner
        parts = [owner.t("widgetQuoteInterval").format(owner.state["quoteIntervalSeconds"])]
        if owner.quote_read_at:
            parts.append(owner.t("quoteTime").format(owner.quote_read_at))
        if owner.quote_state:
            parts.append(owner.t(owner.quote_state))
        self.quote_status.set_text(" · ".join(parts))

    def paint(self):
        self.paint_quote_status()
        owner = self.owner
        state, t = owner.state, owner.t
        cfg = state["widget"]
        hidden = set(cfg["hiddenFields"])
        for field, button in self.sort_buttons.items():
            title = t("potentialProfit" if field == "waUnrealized" else field)
            arrow = (" ↓" if self.order.descending else " ↑") if self.order.field == field else ""
            button.set_label(title + arrow)
            tip = t("sortBy").format(title)
            button.set_tooltip_text(tip)
            button.get_accessible().set_name(tip + arrow)
        if self.row_limit != cfg["visibleRows"]:
            self.manual_size = False
            self.row_limit = cfg["visibleRows"]
        self.resize_handle.set_tooltip_text(t("widgetResize"))
        self.resize_handle.get_accessible().set_name(t("widgetResize"))
        self.set_opacity(cfg["opacity"] / 100)
        for b, key, symbol in self.actions:
            b.set_label(symbol or t(key))
            b.set_tooltip_text(t(key))
            b.get_accessible().set_name(t(key))
        for child in self.body.get_children():
            child.destroy()
        grid = self.badge_grid
        for child in grid.get_children():
            child.destroy()

        def label(markup, tip=None):
            l = Gtk.Label(xalign=0)
            l.set_markup(markup)
            l.set_line_wrap(True)
            l.set_line_wrap_mode(Pango.WrapMode.WORD_CHAR)
            if tip:
                l.set_tooltip_text(tip)
            return l

        def tile():
            v = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=2)
            v.get_style_context().add_class("tile")
            return v

        for i, key in enumerate(k for k in BADGES if k not in hidden):
            v = tile()
            grid.attach(v, i % 2, i // 2, 1, 1)
            v.add(label("<small>" + html.escape(t(key)) + "</small>"))
            source = owner.badges[key]
            markup = source.get_label() if source.get_use_markup() else html.escape(source.get_text())
            v.add(label(markup.replace("#158553", "#9ae5b1").replace("#bc3b3b", "#ffaaa8")))
        rows = [r for r in state["rows"] if r["quantity"] != 0 and r["asset"] not in cfg["hiddenAssets"]]
        if "widgetMarket" not in hidden:
            for r in self.order.order(rows):
                v = tile()
                self.body.add(v)
                heading = "<b>" + html.escape(r["asset"] + "/" + r["currency"]) + "</b>"
                if "spotPrice" not in hidden:
                    price = self.num(r["price"], None)
                    if r["price"] is not None:
                        price += " " + r["currency"]
                    heading += "    " + html.escape(price)
                change = r["change"]
                if "widgetChange" not in hidden:
                    heading += "    Δ " + ("—" if change is None else ("+" if change > 0 else "") + self.num(change, 2) + "%")
                v.add(label(heading, t("widgetChangeHelp")))
                details = Gtk.Box(spacing=6)
                v.add(details)
                fields = Gtk.FlowBox()
                fields.set_selection_mode(Gtk.SelectionMode.NONE)
                fields.set_min_children_per_line(1)
                fields.set_max_children_per_line(3)
                fields.set_column_spacing(6)
                fields.set_row_spacing(2)
                details.pack_start(fields, True, True, 0)
                for key, prop in (("forecastBadgeDay", "day"), ("forecastBadgeWeek", "week"), ("qty", "quantity"), ("waUnrealized", "gain")):
                    if key in hidden:
                        continue
                    val = r[prop]
                    color, tip = "#f3f1f8", None
                    if prop in ("day", "week"):
                        text = t("forecastBadge" + val["direction"]) if val else "—"
                        if val:
                            tip = self.stamp(val["issued"])
                            color = {"UP":"#9ae5b1", "DOWN":"#ffaaa8"}.get(val["direction"], "#e8d59d")
                    else:
                        text = self.num(val)
                        if prop == "gain" and val is not None:
                            text += " " + r["currency"]
                            color = "#9ae5b1" if val > 0 else "#ffaaa8" if val < 0 else color
                    field = label("<small>" + html.escape(t(key)) + '</small>\n<span foreground="' + color + '">' + html.escape(text) + "</span>", tip)
                    if prop == "gain":
                        field.set_xalign(1)
                        field.set_justify(Gtk.Justification.RIGHT)
                        details.pack_end(field, False, False, 0)
                    else:
                        fields.add(field)
            if not rows:
                self.body.add(label(html.escape(t("widgetEmpty"))))
        self.set_busy(owner.busy)
        self.root.show_all()
        grid.set_visible(bool(grid.get_children()))
        self.sort_bar.set_visible("widgetMarket" not in hidden)
        self.scroll.set_visible("widgetMarket" not in hidden)
        if self.scroll.get_visible() and not self.manual_size:
            self.size_list(cfg["visibleRows"])

    def size_list(self, limit):
        rows = self.body.get_children()[:max(1, min(20, limit))]
        width = self.body.get_allocated_width()
        if width <= 1:
            width = max(1, self.get_default_size().width - 2*self.get_border_width() - 18)
        height = sum(row.get_preferred_height_for_width(width)[1] for row in rows)
        height += max(0, len(rows) - 1) * self.body.get_spacing()
        display = self.get_display()
        monitor = display.get_monitor_at_window(self.get_window()) if self.get_window() else display.get_primary_monitor()
        if monitor is None:
            monitor = display.get_monitor(0)
        if monitor:
            fixed = [child for child in self.root.get_children() if child is not self.scroll and child.get_visible()]
            chrome = sum(child.get_preferred_height_for_width(width)[1] for child in fixed)
            chrome += len(fixed) * self.root.get_spacing() + 2 * self.get_border_width() + 4
            height = min(height, monitor.get_workarea().height - chrome)
        height = max(1, height)
        if self.scroll.get_size_request().height != height:
            self.scroll.set_size_request(-1, height)
            # Let GTK fit the configured row count again after a manual drag.
            if self.get_realized():
                self.resize(self.get_size().width, 1)


def options(owner):
    if owner.busy:
        return
    t, cfg = owner.t, owner.state["widget"]
    d = Gtk.Dialog(title=t("widgetOptions"), transient_for=owner.portfolio_widget or owner, modal=True)
    d.set_default_size(380, 480)
    d.add_button(t("widgetClose"), Gtk.ResponseType.CANCEL)
    d.add_button(t("widgetSave"), Gtk.ResponseType.OK)
    scroll = Gtk.ScrolledWindow()
    d.get_content_area().pack_start(scroll, True, True, 0)
    body = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=5)
    body.set_border_width(12)
    scroll.add(body)

    def toggle(text, on):
        c = Gtk.CheckButton.new_with_label(text)
        c.set_active(on)
        body.add(c)
        return c

    login = Gtk.Switch()
    before = startup_file().exists()
    login.set_active(before)
    line = Gtk.Box(spacing=10)
    line.add(Gtk.Label(label=t("widgetStartup")))
    line.add(login)
    body.add(line)
    body.add(Gtk.Label(label=t("widgetOpacity") + " (%)", xalign=0))
    opacity = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, 30, 100, 1)
    opacity.set_digits(0)
    opacity.set_value(cfg["opacity"])
    body.add(opacity)
    body.add(Gtk.Label(label=t("widgetRows"), xalign=0))
    row_count = Gtk.SpinButton.new_with_range(1, 20, 1)
    row_count.set_value(cfg["visibleRows"])
    body.add(row_count)
    body.add(Gtk.Label(label=t("widgetContent"), xalign=0))
    fields = {k: toggle(t(k), k not in cfg["hiddenFields"]) for k in BADGES + FIELDS}
    body.add(Gtk.Label(label=t("widgetAssets"), xalign=0))
    assets = {k: toggle(k, k not in cfg["hiddenAssets"]) for k in sorted({r["asset"] for r in owner.state["rows"] if r["quantity"] != 0})}
    d.show_all()
    owner.editing_widget = True
    try:
        if d.run() == Gtk.ResponseType.OK:
            hidden = set(cfg["hiddenAssets"]) - set(assets)
            hidden.update(k for k, c in assets.items() if not c.get_active())
            enabled = login.get_active()
            if enabled != before:
                set_startup(enabled)
            try:
                owner.session.call("widgetSettings", opacity=int(opacity.get_value()), visibleRows=row_count.get_value_as_int(), hiddenFields=[k for k,c in fields.items() if not c.get_active()], hiddenAssets=sorted(hidden))
            except Exception:
                if enabled != before:
                    set_startup(before)
                raise
            owner.paint(owner.session.call("state"))
    finally:
        d.destroy()
        owner.editing_widget = False
