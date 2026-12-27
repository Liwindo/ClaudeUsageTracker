"""Pure tray helpers (no pystray icon is created)."""

import json
from datetime import datetime, timezone
from pathlib import Path

import pytest

from claude_usage_monitor.models import LimitInfo, UsageData
from claude_usage_monitor.tray import (
    _COLORS,
    _ICON_SIZE,
    _MAX_TIP,
    _band_color,
    _clip_tip,
    _icon_colors,
    _make_icon_image,
    _ring_fill,
)

_CASES = json.loads(
    (Path(__file__).parent / "fixtures" / "tray_icon_cases.json").read_text(encoding="utf-8")
)["cases"]


def test_clip_tip_short_passthrough():
    assert _clip_tip("short") == "short"


def test_clip_tip_long_is_clamped():
    clipped = _clip_tip("x" * 500)
    assert len(clipped) == _MAX_TIP
    assert clipped.endswith("…")


def test_clip_tip_exact_limit_untouched():
    text = "x" * _MAX_TIP
    assert _clip_tip(text) == text


def test_band_color_boundaries():
    assert _band_color(None) == "grey"
    assert _band_color(0) == "green"
    assert _band_color(39) == "green"
    assert _band_color(40) == "yellow"
    assert _band_color(74) == "yellow"
    assert _band_color(75) == "orange"
    assert _band_color(89) == "orange"
    assert _band_color(90) == "red"
    assert _band_color(100) == "red"


@pytest.mark.parametrize("case", _CASES, ids=[c["name"] for c in _CASES])
def test_shared_icon_case(case):
    now = datetime.now(tz=timezone.utc)
    data = UsageData(limits=[
        LimitInfo(key=key, label=key, percent=percent, resets_at=now)
        for key, percent in case["limits"]
    ])
    assert _icon_colors(data) == (case["ring"], case["disc"])
    assert _ring_fill(data) == case["fill"]


def _rgba(name: str) -> tuple[int, int, int, int]:
    h = _COLORS[name].lstrip("#")
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255


# Sample points on the middle row of the 64 px image: the ring spans
# 2..10 px from the left edge, the gap 10..14, the disc starts at 14.
_MID = _ICON_SIZE // 2
_RING_X = 6
_GAP_X = 12


def test_icon_draws_ring_gap_and_disc():
    img = _make_icon_image("green", ring="red")
    assert img.size == (_ICON_SIZE, _ICON_SIZE)
    assert img.getpixel((_MID, _MID)) == _rgba("green")
    assert img.getpixel((_RING_X, _MID)) == _rgba("red")
    assert img.getpixel((_ICON_SIZE - 1 - _RING_X, _MID)) == _rgba("red")
    assert img.getpixel((_GAP_X, _MID))[3] < 40   # transparent gap
    assert img.getpixel((0, 0))[3] == 0            # transparent corner


# Points on the ring's middle radius (26 px): right and left on the middle
# row, and the two right-hand diagonals (45° above and below 3 o'clock).
_RIGHT = (_ICON_SIZE - 1 - _RING_X, _MID)
_LEFT = (_RING_X, _MID)
_UPPER_RIGHT = (_MID + 18, _MID - 18)
_LOWER_RIGHT = (_MID + 18, _MID + 18)


@pytest.mark.parametrize("fill, used, track", [
    (0, [], [_UPPER_RIGHT, _RIGHT, _LOWER_RIGHT, _LEFT]),
    (25, [_UPPER_RIGHT], [_LOWER_RIGHT, _LEFT]),
    (50, [_UPPER_RIGHT, _RIGHT, _LOWER_RIGHT], [_LEFT]),
    (100, [_UPPER_RIGHT, _RIGHT, _LOWER_RIGHT, _LEFT], []),
])
def test_ring_fills_clockwise_from_the_top(fill, used, track):
    img = _make_icon_image("green", ring="yellow", fill=fill)
    for point in used:
        assert img.getpixel(point) == _rgba("yellow"), point
    for point in track:
        assert img.getpixel(point) == _rgba("track"), point
    assert img.getpixel((_MID, _MID)) == _rgba("green")


def test_icon_without_ring_is_a_plain_circle():
    img = _make_icon_image("grey")
    for x in (_RING_X, _GAP_X, _MID):
        assert img.getpixel((x, _MID)) == _rgba("grey")
