"""Usage forecasts: does a limit last until it resets? (R-widget-8, R-widget-9)

Session: extrapolates the pace of the last ``WINDOW_S`` seconds of polls.
Week: extrapolates the average pace since the weekly window started.
Both use only the data every poll already fetches — no extra request. The
same rules live in C# ``SessionForecast.cs``; both run the cases in
``tests/fixtures/forecast_cases.json``.

Utilization arrives in whole percent, so a session pace is only trusted once
the samples span ``MIN_SPAN_S``. A moved ``resets_at`` means a new 5-hour
window: the samples of the old one must not feed the new pace.

The session samples survive an app restart (``to_state`` / ``restore`` and
``save_state`` / ``load_state``): a file is only as useful as its newest
sample is young, so anything older than the pace window is dropped.
"""

from __future__ import annotations

import json
import logging
import math
import os
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from .models import UsageData

logger = logging.getLogger(__name__)

WINDOW_S = 1800       # trailing window the session pace is measured over
MIN_SPAN_S = 600      # shorter spans give no forecast (whole-percent steps)
NEW_WINDOW_S = 600    # resets_at moving further than this = new 5 h window
WEEK_MIN_ELAPSED_S = 86400  # the week's average needs a full day (incl. a night)
CLOCK_SKEW_S = 60     # a stored sample this far in the future = clock went back
STATE_VERSION = 1     # format of the stored session samples

STATE_NONE = "none"          # nothing to show (measuring, at 100 %, window over,
                             # weekly limit used up)
STATE_LASTS = "lasts"        # the limit is not reached before the reset
STATE_RUNS_OUT = "runs_out"  # the limit is reached in `seconds` at this pace


@dataclass(frozen=True)
class Forecast:
    state: str
    seconds: float = 0.0


NONE = Forecast(STATE_NONE)


def estimate(samples: list[tuple[float, int]], resets_at: float) -> Forecast:
    """Forecast from ``(time, percent)`` samples of one window, oldest first.

    Times are seconds on any common clock (the callers use Unix time)."""
    if not samples:
        return NONE
    t, p = samples[-1]
    if p >= 100 or t >= resets_at:
        return NONE
    t0, p0 = samples[0]
    span = t - t0
    if span < MIN_SPAN_S:
        return NONE
    rise = p - p0
    if rise <= 0:
        return Forecast(STATE_LASTS)
    seconds = (100 - p) * span / rise
    if t + seconds >= resets_at:
        return Forecast(STATE_LASTS)
    return Forecast(STATE_RUNS_OUT, seconds)


def estimate_week(t: float, percent: int, window_start: float, resets_at: float) -> Forecast:
    """Weekly forecast from one poll: the average pace since the window
    started, extrapolated to the reset (R-widget-9).

    Needs ``WEEK_MIN_ELAPSED_S`` of the week, so that at least one night is in
    the average; before that a busy morning would be extrapolated to the
    whole week."""
    if percent >= 100 or t >= resets_at:
        return NONE
    elapsed = t - window_start
    if elapsed < WEEK_MIN_ELAPSED_S:
        return NONE
    if percent <= 0:
        return Forecast(STATE_LASTS)
    seconds = (100 - percent) * elapsed / percent
    if t + seconds >= resets_at:
        return Forecast(STATE_LASTS)
    return Forecast(STATE_RUNS_OUT, seconds)


def week_forecast(data: UsageData) -> Forecast:
    """Weekly forecast for the bucket behind the widget's weekly bar."""
    li = data.weekly_limit
    if li is None:
        return NONE
    return estimate_week(
        data.fetched_at.timestamp(), li.percent,
        data.week_start_of(li).timestamp(), li.resets_at.timestamp(),
    )


class SessionForecaster:
    """Keeps the samples of the current 5-hour window. One caller thread."""

    def __init__(self) -> None:
        self._samples: list[tuple[float, int]] = []
        self._resets_at: float | None = None
        # Last percent of restored samples until the first live poll checks it.
        self._restored_percent: int | None = None

    def observe(self, t: float, percent: int, resets_at: float) -> Forecast:
        new_window = (
            self._resets_at is None
            or abs(resets_at - self._resets_at) > NEW_WINDOW_S
            or (self._samples and t < self._samples[-1][0])  # clock went back
            # Within a window usage never falls: restored samples that are
            # higher belong to another account, or the limits were reset.
            or (self._restored_percent is not None and percent < self._restored_percent)
        )
        self._restored_percent = None
        if new_window:
            self._samples.clear()
        self._resets_at = resets_at
        self._samples.append((t, percent))
        while self._samples[0][0] < t - WINDOW_S:
            self._samples.pop(0)
        return estimate(self._samples, resets_at)

    def observe_data(self, data: UsageData) -> Forecast:
        li = next((li for li in data.limits if li.key == "five_hour"), None)
        if li is None:
            return NONE
        forecast = self.observe(
            data.fetched_at.timestamp(), li.percent, li.resets_at.timestamp()
        )
        # A used-up weekly limit freezes the session value: its flat pace
        # would read "lasts until reset" while no message is accepted at all.
        return NONE if data.exhausted_weekly is not None else forecast

    def to_state(self) -> dict[str, Any] | None:
        """The samples to store, or None while there are none."""
        if self._resets_at is None or not self._samples:
            return None
        return {
            "version": STATE_VERSION,
            "resets_at": self._resets_at,
            "samples": [[t, p] for t, p in self._samples],
        }

    def restore(self, state: Any, now: float) -> bool:
        """Take over stored samples if they can still feed a forecast.

        Rejected (returns False) when the state is malformed, its newest
        sample is older than the pace window (the PC was off too long) or in
        the future (the clock went back), or its window is already over. The
        first live poll then still applies the usual window checks, plus: a
        lower percent than the stored one drops the samples."""
        samples = _valid_samples(state)
        if samples is None:
            return False
        resets_at = float(state["resets_at"])
        newest = samples[-1][0]
        if newest < now - WINDOW_S or newest > now + CLOCK_SKEW_S or resets_at <= now:
            return False
        self._samples = samples
        self._resets_at = resets_at
        self._restored_percent = samples[-1][1]
        return True


def _number(value: Any) -> bool:
    return (isinstance(value, (int, float)) and not isinstance(value, bool)
            and math.isfinite(value))


def _valid_samples(state: Any) -> list[tuple[float, int]] | None:
    """The samples of a stored state, or None if anything is off."""
    if not isinstance(state, dict) or state.get("version") != STATE_VERSION:
        return None
    raw = state.get("samples")
    if not _number(state.get("resets_at")) or not isinstance(raw, list) or not raw:
        return None
    samples: list[tuple[float, int]] = []
    for item in raw:
        if not (isinstance(item, list) and len(item) == 2 and _number(item[0])
                and isinstance(item[1], int) and not isinstance(item[1], bool)
                and 0 <= item[1] <= 100):
            return None
        if samples and item[0] < samples[-1][0]:
            return None
        samples.append((float(item[0]), item[1]))
    return samples


def load_state(path: Path) -> Any:
    """The stored state, or None if there is none or it cannot be read."""
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except FileNotFoundError:
        return None
    except (OSError, ValueError) as exc:
        logger.warning("Ignoring unreadable forecast file %s: %s", path, exc)
        return None


def save_state(path: Path, state: dict[str, Any] | None) -> None:
    """Write the state atomically (temp file, then replace), so a crash or
    power cut never leaves half a file. Failures are logged, never raised."""
    if state is None:
        return
    tmp = path.with_name(path.name + ".tmp")
    try:
        path.parent.mkdir(parents=True, exist_ok=True)
        tmp.write_text(json.dumps(state), encoding="utf-8")
        os.replace(tmp, path)
    except OSError as exc:
        logger.warning("Could not save forecast file %s: %s", path, exc)
