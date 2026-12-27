"""Data models for claude.ai usage API responses.

All field names mirror the actual /api/organizations/{orgId}/usage response
(reverse-engineered — may break if Anthropic changes the schema).
"""

from __future__ import annotations

from dataclasses import dataclass, field
from datetime import datetime, timedelta, timezone
from typing import Any

from .i18n import tr


def _parse_time(raw: Any) -> datetime | None:
    """ISO-8601 timestamp as an aware datetime (naive = UTC), else None."""
    if not isinstance(raw, str):
        return None
    try:
        parsed = datetime.fromisoformat(raw)
    except ValueError:
        return None
    return parsed if parsed.tzinfo is not None else parsed.replace(tzinfo=timezone.utc)


def _parse_week_start(payload: dict[str, Any]) -> datetime | None:
    """Start of the all-models weekly window.

    REVERSE-ENGINEERED: ``seven_day_breakdown.window_started_at`` (seen
    2026-12). The same response also carries ``pace`` and ``indicator``,
    null so far — probably claude.ai's own forecast; adopt them once a real
    value has been seen.
    """
    breakdown = payload.get("seven_day_breakdown")
    if not isinstance(breakdown, dict):
        return None
    return _parse_time(breakdown.get("window_started_at"))


# Anthropic uses internal codenames for some model-specific weekly buckets.
# Mapping is inferred from context; "omelette" appears to be Opus-class.
# Values are translation keys (see locales/en.py); unmapped buckets get
# "bucket.unknown". The dict order doubles as the display sort order.
# REVERSE-ENGINEERED: update if Anthropic renames these.
_CODENAME_LABELS: dict[str, str] = {
    "five_hour": "bucket.session",
    "seven_day": "bucket.weekly",
    "seven_day_opus": "bucket.opus_weekly",
    "seven_day_sonnet": "bucket.sonnet_weekly",
    "seven_day_omelette": "bucket.opus_weekly",     # internal codename
    "seven_day_cowork": "bucket.teams_weekly",      # internal codename
    "seven_day_oauth_apps": "bucket.oauth_weekly",
    "iguana_necktie": "bucket.unknown",
    "tangelo": "bucket.unknown",
    "omelette_promotional": "bucket.opus_promo",
}

# Buckets that make up the widget's weekly bar and the tray icon's ring.
# REVERSE-ENGINEERED: same codenames as above.
_WEEKLY_KEYS = (
    "seven_day", "seven_day_sonnet", "seven_day_opus",
    "seven_day_omelette", "seven_day_cowork",
)

# The weekly limit across all models: at 100 % no session can be used at all
# (a model-specific weekly bucket only blocks that model).
_ALL_MODELS_WEEKLY_KEY = "seven_day"


def format_countdown(seconds: float) -> str:
    """Duration as hours + minutes, e.g. '3h 42m'; below an hour '42m';
    from a day on days + hours, e.g. '2d 4h' (the weekly reset)."""
    secs = max(0, int(seconds))
    h, remainder = divmod(secs, 3600)
    m = remainder // 60
    if h >= 24:
        days, h = divmod(h, 24)
        return tr("countdown.days_hours", days=days, hours=h)
    if h:
        return tr("countdown.hours_minutes", hours=h, minutes=m)
    return tr("countdown.minutes", minutes=m)


@dataclass
class LimitInfo:
    """One usage bucket (e.g. five_hour, seven_day_omelette)."""

    key: str
    label: str
    percent: int          # 0–100, already parsed by the API
    resets_at: datetime

    @property
    def resets_in_seconds(self) -> float:
        now = datetime.now(tz=timezone.utc)
        delta = self.resets_at - now
        return max(0.0, delta.total_seconds())

    @property
    def reset_countdown(self) -> str:
        """Human-readable countdown string, e.g. '3h 42m'."""
        # An expired window is a caller-level state (the widget shows
        # "waiting for first message"); the countdown stays a duration.
        return format_countdown(self.resets_in_seconds)

    @classmethod
    def _parse_utilization(cls, raw: Any) -> int:
        """Extract integer percent from the utilization field.

        As of 2026-05 the API returns a plain float already in 0–100 range
        (e.g. 13.0 = 13 %).  Earlier responses used a dict with parsedValue/source;
        that branch is kept for backwards compatibility.
        REVERSE-ENGINEERED: schema inferred from real response.
        """
        if isinstance(raw, dict):
            parsed = raw.get("parsedValue")
            if parsed is not None:
                return int(parsed)
            source = raw.get("source")
            if source is not None:
                return int(float(source))
        if isinstance(raw, (int, float)):
            return int(float(raw))
        return 0

    @classmethod
    def from_api(cls, key: str, data: dict[str, Any]) -> LimitInfo:
        # `key` is only interpolated by the "bucket.unknown" template;
        # str.format ignores it for the fixed labels.
        label = tr(_CODENAME_LABELS.get(key, "bucket.unknown"), key=key)
        percent = cls._parse_utilization(data.get("utilization", 0))
        try:
            resets_at = datetime.fromisoformat(data["resets_at"])
            if resets_at.tzinfo is None:
                # A naive datetime would make resets_in_seconds raise TypeError
                # (aware minus naive) on every countdown render.
                resets_at = resets_at.replace(tzinfo=timezone.utc)
        except (KeyError, TypeError, ValueError):
            resets_at = datetime.now(tz=timezone.utc)
        return cls(key=key, label=label, percent=percent, resets_at=resets_at)


@dataclass
class UsageData:
    """Parsed snapshot of all claude.ai usage limits."""

    limits: list[LimitInfo] = field(default_factory=list)
    fetched_at: datetime = field(default_factory=lambda: datetime.now(tz=timezone.utc))
    subscription_tier: str = "unknown"
    # Start of the all-models weekly window, if the response names it.
    week_started_at: datetime | None = None

    @classmethod
    def from_api_response(
        cls,
        payload: dict[str, Any],
        subscription_tier: str = "unknown",
    ) -> UsageData:
        """Parse the raw /usage JSON into a UsageData instance.

        A real usage bucket is a dict carrying a non-null ``utilization``.
        Unknown *bucket* keys still get a generic "Unknown (…)" label so
        nothing silently disappears if Anthropic adds new buckets — but sibling
        metadata objects in the same response (``extra_usage``, ``spend``, …)
        are dicts too with no usable utilization, and must be skipped so they
        never leak into the UI as an "Unknown (…)" bucket.
        REVERSE-ENGINEERED: schema inferred from real response.
        """
        limits: list[LimitInfo] = []

        for key, value in payload.items():
            if not isinstance(value, dict):
                continue
            # Presence of a non-null utilization is what marks a genuine bucket
            # (five_hour, seven_day, future codenames) apart from metadata
            # objects like `spend` (no utilization) or `extra_usage`
            # (utilization: null).
            if value.get("utilization") is None:
                continue
            limits.append(LimitInfo.from_api(key, value))

        # Stable display order: session first, then weekly buckets
        _order = list(_CODENAME_LABELS.keys())
        limits.sort(key=lambda li: _order.index(li.key) if li.key in _order else 999)

        return cls(
            limits=limits,
            subscription_tier=subscription_tier,
            week_started_at=_parse_week_start(payload),
        )

    @property
    def highest_percent(self) -> int:
        """The worst-case utilization across all active buckets."""
        if not self.limits:
            return 0
        return max(li.percent for li in self.limits)

    @property
    def session_percent(self) -> int | None:
        """Percent for the five-hour session bucket, or None if absent."""
        for li in self.limits:
            if li.key == "five_hour":
                return li.percent
        return None

    @property
    def weekly_limit(self) -> LimitInfo | None:
        """The bucket behind the widget's weekly bar and the tray ring.

        On Max plans the API exposes multiple model-specific weekly buckets
        (e.g. seven_day_opus + seven_day_sonnet). Returning just the first one
        could under-report; we surface the most-used bucket instead (the first
        in display order on a tie). Without any known weekly bucket, the worst
        non-session bucket stands in.
        """
        weekly = [li for li in self.limits if li.key in _WEEKLY_KEYS]
        if not weekly:
            weekly = [li for li in self.limits if li.key != "five_hour"]
        return max(weekly, key=lambda li: li.percent) if weekly else None

    @property
    def weekly_percent(self) -> int | None:
        """Worst-case weekly utilization (see ``weekly_limit``)."""
        li = self.weekly_limit
        return li.percent if li is not None else None

    def week_start_of(self, li: LimitInfo) -> datetime:
        """Start of a weekly bucket's window: the start the response names
        for the all-models week, else seven days before its reset (the weekly
        reset is a fixed time each week)."""
        if li.key == _ALL_MODELS_WEEKLY_KEY and self.week_started_at is not None:
            return self.week_started_at
        return li.resets_at - timedelta(days=7)

    @property
    def exhausted_weekly(self) -> LimitInfo | None:
        """The all-models weekly bucket when it is used up, else None.

        While it is, claude.ai accepts no message at all until its reset, so
        the session value no longer says anything about what can be done."""
        for li in self.limits:
            if li.key == _ALL_MODELS_WEEKLY_KEY and li.percent >= 100:
                return li
        return None

    def tooltip_text(self) -> str:
        """Short one-line tooltip for the tray icon."""
        parts = [f"{li.label} {li.percent}%" for li in self.limits]
        return " · ".join(parts) if parts else tr("tooltip.no_data")
