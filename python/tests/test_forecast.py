"""Session forecast (R-widget-8): shared cases + the UsageData entry point."""

from __future__ import annotations

import json
from datetime import datetime, timedelta, timezone
from pathlib import Path

import pytest

from claude_usage_monitor.forecast import (
    STATE_LASTS,
    STATE_NONE,
    STATE_RUNS_OUT,
    SessionForecaster,
    estimate_week,
    load_state,
    save_state,
    week_forecast,
)
from claude_usage_monitor.models import LimitInfo, UsageData

_FIXTURE = json.loads(
    (Path(__file__).parent / "fixtures" / "forecast_cases.json").read_text(encoding="utf-8")
)
_CASES = _FIXTURE["cases"]
_WEEK_CASES = _FIXTURE["week_cases"]
_RESTORE_CASES = _FIXTURE["restore_cases"]


def _assert_expect(result, expect):
    assert result.state == expect["state"]
    if result.state == STATE_RUNS_OUT:
        assert result.seconds == pytest.approx(expect["seconds"], abs=1e-6)


@pytest.mark.parametrize("case", _CASES, ids=[c["name"] for c in _CASES])
def test_shared_case(case):
    fc = SessionForecaster()
    result = None
    for t, percent, resets_at in case["obs"]:
        result = fc.observe(t, percent, resets_at)
    _assert_expect(result, case["expect"])


@pytest.mark.parametrize("case", _WEEK_CASES, ids=[c["name"] for c in _WEEK_CASES])
def test_shared_week_case(case):
    _assert_expect(estimate_week(*case["poll"]), case["expect"])


@pytest.mark.parametrize("case", _RESTORE_CASES, ids=[c["name"] for c in _RESTORE_CASES])
def test_shared_restore_case(case):
    fc = SessionForecaster()
    fc.restore(case["state"], case["now"])
    result = None
    for t, percent, resets_at in case["obs"]:
        result = fc.observe(t, percent, resets_at)
    _assert_expect(result, case["expect"])


def _data(at: datetime, percent: int, resets_at: datetime, key: str = "five_hour") -> UsageData:
    li = LimitInfo(key=key, label="x", percent=percent, resets_at=resets_at)
    return UsageData(limits=[li], fetched_at=at)


def test_observe_data_uses_the_session_bucket_and_fetch_time():
    start = datetime(2026, 10, 19, 12, 0, tzinfo=timezone.utc)
    reset = start + timedelta(hours=4)
    fc = SessionForecaster()
    fc.observe_data(_data(start, 10, reset))
    result = fc.observe_data(_data(start + timedelta(minutes=10), 20, reset))
    assert result.state == STATE_RUNS_OUT
    assert result.seconds == pytest.approx(4800)  # 80 % left at 1 %/min


def test_observe_data_without_session_bucket_is_none():
    now = datetime(2026, 10, 19, 12, 0, tzinfo=timezone.utc)
    fc = SessionForecaster()
    data = _data(now, 50, now + timedelta(days=2), key="seven_day")
    assert fc.observe_data(data).state == STATE_NONE


def test_used_up_week_shows_no_forecast():
    # The session value freezes once the week is used up; its flat pace must
    # not read "lasts until reset" while no message is accepted.
    start = datetime(2026, 10, 19, 12, 0, tzinfo=timezone.utc)
    reset = start + timedelta(hours=2)
    week_reset = start + timedelta(days=3)
    fc = SessionForecaster()
    result = None
    for i in range(25):
        at = start + timedelta(seconds=30 * i)
        data = _data(at, 40, reset)
        data.limits.append(LimitInfo(key="seven_day", label="x", percent=100, resets_at=week_reset))
        result = fc.observe_data(data)
    assert result.state == STATE_NONE


def test_week_forecast_uses_the_window_start_from_the_response():
    start = datetime(2026, 12, 20, 9, 0, tzinfo=timezone.utc)
    at = start + timedelta(days=2)
    data = UsageData(
        limits=[
            LimitInfo("five_hour", "s", 10, at + timedelta(hours=3)),
            LimitInfo("seven_day", "w", 60, start + timedelta(days=7)),
        ],
        fetched_at=at,
        week_started_at=start,
    )
    result = week_forecast(data)
    assert result.state == STATE_RUNS_OUT
    assert result.seconds == pytest.approx(115200)  # 40 % left at 30 %/day


def test_week_forecast_falls_back_to_seven_days_before_the_reset():
    reset = datetime(2026, 12, 27, 9, 0, tzinfo=timezone.utc)
    at = reset - timedelta(days=5)   # two days into the week
    data = UsageData(limits=[LimitInfo("seven_day", "w", 60, reset)], fetched_at=at)
    assert week_forecast(data).seconds == pytest.approx(115200)


def test_week_forecast_without_weekly_bucket_is_none():
    now = datetime(2026, 12, 20, 9, 0, tzinfo=timezone.utc)
    data = UsageData(limits=[LimitInfo("five_hour", "s", 10, now)], fetched_at=now)
    assert week_forecast(data).state == STATE_NONE


def test_state_round_trip_through_the_file(tmp_path):
    path = tmp_path / "sub" / "forecast.json"
    fc = SessionForecaster()
    fc.observe(1000, 10, 9000)
    fc.observe(1600, 20, 9000)
    save_state(path, fc.to_state())
    assert not path.with_name("forecast.json.tmp").exists()

    restored = SessionForecaster()
    assert restored.restore(load_state(path), 1700)
    assert restored.to_state() == fc.to_state()


def test_nothing_to_save_writes_no_file(tmp_path):
    path = tmp_path / "forecast.json"
    save_state(path, SessionForecaster().to_state())
    assert not path.exists()


def test_missing_or_corrupt_file_loads_as_none(tmp_path):
    assert load_state(tmp_path / "missing.json") is None
    broken = tmp_path / "forecast.json"
    broken.write_text("{not json", encoding="utf-8")
    assert load_state(broken) is None
    assert SessionForecaster().restore(load_state(broken), 0) is False


def test_idle_session_lasts_after_measuring():
    start = datetime(2026, 10, 19, 12, 0, tzinfo=timezone.utc)
    reset = start + timedelta(hours=2)
    fc = SessionForecaster()
    states = [
        fc.observe_data(_data(start + timedelta(seconds=30 * i), 40, reset)).state
        for i in range(25)
    ]
    assert states[:20] == [STATE_NONE] * 20   # first 10 min: measuring
    assert states[20:] == [STATE_LASTS] * 5
