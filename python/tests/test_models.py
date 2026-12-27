"""Parsing of the reverse-engineered /usage response."""

from datetime import datetime, timedelta, timezone

from claude_usage_monitor.models import LimitInfo, UsageData


def li(key="five_hour", percent=50):
    return LimitInfo(
        key=key, label=key, percent=percent,
        resets_at=datetime.now(tz=timezone.utc),
    )


def test_utilization_plain_float():
    info = LimitInfo.from_api("five_hour", {"utilization": 13.0, "resets_at": None})
    assert info.percent == 13


def test_utilization_legacy_dict_parsed_value():
    info = LimitInfo.from_api(
        "five_hour", {"utilization": {"parsedValue": 42}, "resets_at": None}
    )
    assert info.percent == 42


def test_utilization_legacy_dict_source():
    info = LimitInfo.from_api(
        "five_hour", {"utilization": {"source": "7.5"}, "resets_at": None}
    )
    assert info.percent == 7


def test_utilization_garbage_defaults_to_zero():
    info = LimitInfo.from_api("five_hour", {"utilization": "n/a", "resets_at": None})
    assert info.percent == 0


def test_naive_resets_at_is_treated_as_utc():
    info = LimitInfo.from_api(
        "five_hour", {"utilization": 50, "resets_at": "2030-01-01T00:00:00"}
    )
    assert info.resets_at.tzinfo is not None
    assert info.resets_in_seconds > 0  # must not raise aware-minus-naive


def test_unknown_bucket_gets_generic_label():
    info = LimitInfo.from_api("brand_new_bucket", {"utilization": 1, "resets_at": None})
    assert "brand_new_bucket" in info.label


def test_from_api_response_skips_extra_usage_and_nulls():
    data = UsageData.from_api_response({
        "five_hour": {"utilization": 12, "resets_at": "2030-01-01T00:00:00+00:00"},
        "seven_day": None,
        "extra_usage": {"foo": 1},
        "new_bucket": {"utilization": 3, "resets_at": None},
    })
    keys = [x.key for x in data.limits]
    assert "five_hour" in keys
    assert "new_bucket" in keys
    assert "extra_usage" not in keys
    assert "seven_day" not in keys


def test_from_api_response_skips_metadata_objects_without_utilization():
    # The live /usage response carries sibling metadata objects that are not
    # usage buckets — `spend` (added 2026-07) and `extra_usage` are both JSON
    # objects but have no numeric utilization. They must not leak into the
    # tooltip as an "Unknown (…)" bucket (regression: `spend` showed up as
    # "Unknown (spend)" behind the weekly value).
    data = UsageData.from_api_response({
        "five_hour": {"utilization": 69, "resets_at": None},
        "seven_day": {"utilization": 49, "resets_at": None},
        "spend": {"used": {"amount_minor": 0}, "percent": 0, "enabled": False},
        "extra_usage": {"is_enabled": False, "utilization": None},
    })
    keys = [x.key for x in data.limits]
    assert keys == ["five_hour", "seven_day"]
    assert "spend" not in keys


def test_highest_and_session_percent():
    data = UsageData(limits=[li("five_hour", 30), li("seven_day", 80)])
    assert data.highest_percent == 80
    assert data.session_percent == 30
    assert UsageData().highest_percent == 0
    assert UsageData().session_percent is None


def test_weekly_percent_prefers_worst_weekly_bucket():
    data = UsageData(limits=[
        li("five_hour", 99), li("seven_day_opus", 40), li("seven_day_sonnet", 70),
    ])
    assert data.weekly_percent == 70


def test_weekly_percent_falls_back_to_non_session_buckets():
    assert UsageData(limits=[li("five_hour", 99), li("mystery_bucket", 12)]).weekly_percent == 12
    assert UsageData(limits=[li("five_hour", 99)]).weekly_percent is None
    assert UsageData().weekly_percent is None


def test_weekly_limit_ties_go_to_display_order():
    first, second = li("seven_day", 50), li("seven_day_opus", 50)
    assert UsageData(limits=[li("five_hour", 1), first, second]).weekly_limit is first


def test_week_start_is_parsed_from_the_breakdown():
    payload = {
        "seven_day": {"utilization": 10, "resets_at": "2026-12-27T09:00:00+00:00"},
        "seven_day_breakdown": {"window_started_at": "2026-12-20T09:00:00Z", "rows": []},
    }
    data = UsageData.from_api_response(payload)
    assert data.week_started_at == datetime(2026, 12, 20, 9, 0, tzinfo=timezone.utc)
    # The breakdown has no utilization: it must not become a bucket.
    assert [x.key for x in data.limits] == ["seven_day"]


def test_week_start_missing_or_broken_is_none():
    assert UsageData.from_api_response({}).week_started_at is None
    assert UsageData.from_api_response(
        {"seven_day_breakdown": {"window_started_at": "soon"}}
    ).week_started_at is None


def test_exhausted_weekly_is_only_the_all_models_bucket_at_100():
    full = li("seven_day", 100)
    assert UsageData(limits=[li("five_hour", 5), full]).exhausted_weekly is full
    assert UsageData(limits=[li("five_hour", 5), li("seven_day", 99)]).exhausted_weekly is None
    # A model-specific weekly limit only blocks that model.
    assert UsageData(limits=[li("seven_day", 20), li("seven_day_opus", 100)]).exhausted_weekly is None


def test_format_countdown_switches_to_days_from_24_hours():
    from claude_usage_monitor.models import format_countdown

    assert format_countdown(42 * 60) == "42m"
    assert format_countdown(23 * 3600 + 59 * 60) == "23h 59m"
    assert format_countdown(24 * 3600) == "1d 0h"
    assert format_countdown(2 * 86400 + 4 * 3600 + 59 * 60) == "2d 4h"


def test_reset_countdown_format():
    info = li()
    assert info.reset_countdown  # never empty, never raises


def test_reset_countdown_expired_is_plain_zero():
    # Callers decide what an expired window means (the widget shows its own
    # "waiting for first message" state); the countdown itself must stay a
    # duration and never a sentence fragment like "resetting…".
    info = LimitInfo(
        key="five_hour", label="x", percent=0,
        resets_at=datetime.now(tz=timezone.utc) - timedelta(hours=1),
    )
    assert info.reset_countdown == "0m"
