"""System tray icon: weekly progress ring around a session disc, both colour-coded."""

from __future__ import annotations

import os
from typing import Callable

from PIL import Image, ImageDraw
import pystray

from . import __version__
from .config import log_file_path, _config_dir
from .i18n import tr
from .models import UsageData

_ICON_SIZE = 64

# NOTIFYICONDATAW.szTip is a fixed WCHAR[128] buffer (incl. NUL terminator);
# pystray passes the title through unclipped and ctypes raises ValueError for
# anything longer — which would make every poll cycle fail.
_MAX_TIP = 127


def _clip_tip(text: str) -> str:
    return text if len(text) <= _MAX_TIP else text[: _MAX_TIP - 1] + "…"

_COLORS = {
    "green":  "#22c55e",
    "yellow": "#eab308",
    "orange": "#f97316",
    "red":    "#ef4444",
    "grey":   "#6b7280",
    # The unused rest of the weekly ring. Darker than "grey" (no data), so a
    # nearly empty week does not read as an error.
    "track":  "#4b5563",
}


def _band_color(percent: int | None) -> str:
    """Same bands as the widget's bars (widget._pct_color). Orange and red
    start where claude.ai itself warns (its usage `meter`: warning 75,
    critical 90); yellow gives an earlier hint."""
    if percent is None:
        return "grey"
    if percent >= 90:
        return "red"
    if percent >= 75:
        return "orange"
    if percent >= 40:
        return "yellow"
    return "green"


def _icon_colors(data: UsageData) -> tuple[str | None, str]:
    """(ring, disc) colours for the tray icon (R-tray-2).

    The ring shows the weekly value, the disc the session value — the same
    values and colours as the widget's two bars. ``ring`` is None when there
    is only one value: the icon is then a plain circle in that value's colour.
    The same rules live in C# ``TrayIcon.IconColors``; both run the cases in
    ``tests/fixtures/tray_icon_cases.json``.
    """
    session = data.session_percent
    weekly = data.weekly_percent
    if session is None and weekly is None:
        return None, "grey"
    if session is None:
        return None, _band_color(weekly)
    if weekly is None:
        return None, _band_color(session)
    # A used-up weekly limit blocks every session: a green disc would claim
    # there is room to work.
    disc = "red" if data.exhausted_weekly is not None else _band_color(session)
    return _band_color(weekly), disc


def _ring_fill(data: UsageData) -> int | None:
    """How much of the weekly ring is filled, in percent (0–100), or None when
    the icon has no ring (see ``_icon_colors``). Same rule in C#
    ``TrayIcon.RingFill``; cases in ``tests/fixtures/tray_icon_cases.json``."""
    if data.session_percent is None or data.weekly_percent is None:
        return None
    return max(0, min(100, data.weekly_percent))


# Proportions of a 16 px tray icon, scaled to _ICON_SIZE: 0.5 px margin, a
# 2 px weekly ring, a 1 px transparent gap that keeps the two colours apart,
# and the session disc in the middle.
#
# Ring width: owner's choice of 2026-12-26 after three widths were compared
# side by side in the real tray (125 % scaling = 20 px icon; margin and gap
# unchanged). Same values in C# TrayIcon.RenderCircle.
#   0.125 of the icon: 2.5 px ring, disc ~11 px  <- kept
#   0.175 of the icon: 3.5 px ring, disc  ~9 px  (medium)
#   0.225 of the icon: 4.5 px ring, disc  ~7 px  (too thick: disc barely visible)
_MARGIN = _ICON_SIZE / 32
_RING = _ICON_SIZE * 2 / 16
_GAP = _ICON_SIZE / 16
_SUPERSAMPLE = 4  # ImageDraw has no anti-aliasing: draw large, scale down


def _make_icon_image(disc: str, ring: str | None = None, fill: int = 100) -> Image.Image:
    """Session disc inside a weekly ring (or a plain circle without ``ring``)
    on a transparent background.

    The ring is a progress ring: ``fill`` percent of it, clockwise from 12
    o'clock, in the ``ring`` colour, the rest in the darker "track" grey. So
    the ring shows roughly how much of the week is left, not only its colour
    band (owner's choice of 2026-12-27 after side-by-side tray tests; the
    alternative with a green rest lost the used part below 40 %, where it is
    green too)."""
    big = _ICON_SIZE * _SUPERSAMPLE
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    # On an RGBA image ImageDraw writes pixels without blending, so the
    # transparent fill below really cuts the gap out of the ring.
    draw = ImageDraw.Draw(img)

    def circle(inset: float, fill) -> None:
        px = inset * _SUPERSAMPLE
        draw.ellipse([px, px, big - px, big - px], fill=fill)

    def colour(name: str) -> str:
        return _COLORS.get(name, _COLORS["grey"])

    if ring is None:
        circle(_MARGIN, colour(disc))
    else:
        circle(_MARGIN, _COLORS["track"])
        fill = max(0, min(100, fill))
        if fill >= 100:
            circle(_MARGIN, colour(ring))
        elif fill > 0:
            px = _MARGIN * _SUPERSAMPLE
            # PIL angles run clockwise from 3 o'clock: -90 is 12 o'clock.
            draw.pieslice([px, px, big - px, big - px], -90, -90 + 360 * fill / 100,
                          fill=colour(ring))
        circle(_MARGIN + _RING, (0, 0, 0, 0))
        circle(_MARGIN + _RING + _GAP, colour(disc))
    return img.resize((_ICON_SIZE, _ICON_SIZE), Image.LANCZOS)


class TrayIcon:
    """Wrapper around pystray.Icon.

    Args:
        on_click_open:  called when the user clicks the icon (open popup).
        on_click_refresh: called when the user chooses "Refresh now".
        on_check_updates: called when the user chooses "Check for updates".
        on_release_notes: called when the user chooses "Release notes".
        on_quit: called when the user chooses "Quit".
    """

    def __init__(
        self,
        on_click_open: Callable[[], None],
        on_click_refresh: Callable[[], None],
        on_check_updates: Callable[[], None],
        on_release_notes: Callable[[], None],
        on_quit: Callable[[], None],
    ) -> None:
        self._on_click_open = on_click_open
        self._on_click_refresh = on_click_refresh
        self._on_check_updates = on_check_updates
        self._on_release_notes = on_release_notes
        self._on_quit = on_quit
        self._icon = self._build_icon()

    def _build_icon(self) -> pystray.Icon:
        menu = pystray.Menu(
            # Disabled header line — shows which version is running.
            pystray.MenuItem(
                f"Claude Usage Tracker v{__version__}", None, enabled=False
            ),
            pystray.Menu.SEPARATOR,
            pystray.MenuItem(tr("tray.menu.show_hide"), self._open, default=True),
            pystray.MenuItem(tr("tray.menu.refresh"), self._refresh),
            pystray.MenuItem(tr("tray.menu.check_updates"), self._check_updates),
            pystray.MenuItem(tr("tray.menu.release_notes"), self._release_notes),
            pystray.Menu.SEPARATOR,
            pystray.MenuItem(tr("tray.menu.view_log"), self._view_log),
            pystray.MenuItem(tr("tray.menu.open_appdata"), self._open_appdata),
            pystray.Menu.SEPARATOR,
            pystray.MenuItem(tr("tray.menu.quit"), self._quit),
        )
        icon = pystray.Icon(
            name="claude-usage-monitor",
            icon=_make_icon_image("grey"),
            title=_clip_tip(tr("tray.loading")),
            menu=menu,
        )
        return icon

    # pystray callbacks run on the pystray internal thread
    def _open(self, icon: pystray.Icon, item: pystray.MenuItem) -> None:
        self._on_click_open()

    def _refresh(self, icon: pystray.Icon, item: pystray.MenuItem) -> None:
        self._on_click_refresh()

    def _check_updates(self, icon: pystray.Icon, item: pystray.MenuItem) -> None:
        self._on_check_updates()

    def _release_notes(self, icon: pystray.Icon, item: pystray.MenuItem) -> None:
        self._on_release_notes()

    def _quit(self, icon: pystray.Icon, item: pystray.MenuItem) -> None:
        self._on_quit()

    def _view_log(self, icon: pystray.Icon, item: pystray.MenuItem) -> None:
        p = log_file_path()
        if not p.exists():
            # Touch an empty file so the click never appears to do nothing
            # (logging only writes once something is logged at the active level).
            p.parent.mkdir(parents=True, exist_ok=True)
            p.touch()
        os.startfile(str(p))

    def _open_appdata(self, icon: pystray.Icon, item: pystray.MenuItem) -> None:
        d = _config_dir()
        d.mkdir(parents=True, exist_ok=True)
        os.startfile(str(d))

    def run(self) -> None:
        """Start the tray icon in its own thread (non-blocking)."""
        self._icon.run_detached()

    def stop(self) -> None:
        self._icon.stop()

    def update(self, data: UsageData) -> None:
        """Refresh icon colours and tooltip from fresh UsageData."""
        ring, disc = _icon_colors(data)
        fill = _ring_fill(data)
        self._icon.icon = _make_icon_image(disc, ring, 100 if fill is None else fill)
        self._icon.title = _clip_tip(data.tooltip_text())

    def set_error(self, message: str) -> None:
        """Switch to grey icon and show error in tooltip."""
        self._icon.icon = _make_icon_image("grey")
        self._icon.title = _clip_tip(tr("tray.error", message=message))
