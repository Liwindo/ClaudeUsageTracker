// Parsing of the reverse-engineered /usage response.

using System.Text.Json;
using Xunit;

namespace ClaudeUsageTracker.Tests;

public class ModelsTests
{
    public ModelsTests() => I18n.Init("en");

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    private static LimitInfo Li(string key = "five_hour", int percent = 50) => new()
    {
        Key = key,
        Label = key,
        Percent = percent,
        ResetsAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public void UtilizationPlainFloat()
    {
        var info = LimitInfo.FromApi("five_hour", Json("""{"utilization": 13.0, "resets_at": null}"""));
        Assert.Equal(13, info.Percent);
    }

    [Fact]
    public void UtilizationLegacyDictParsedValue()
    {
        var info = LimitInfo.FromApi("five_hour", Json("""{"utilization": {"parsedValue": 42}, "resets_at": null}"""));
        Assert.Equal(42, info.Percent);
    }

    [Fact]
    public void UtilizationLegacyDictSource()
    {
        var info = LimitInfo.FromApi("five_hour", Json("""{"utilization": {"source": "7.5"}, "resets_at": null}"""));
        Assert.Equal(7, info.Percent);
    }

    [Fact]
    public void UtilizationGarbageDefaultsToZero()
    {
        var info = LimitInfo.FromApi("five_hour", Json("""{"utilization": "n/a", "resets_at": null}"""));
        Assert.Equal(0, info.Percent);
    }

    [Fact]
    public void NaiveResetsAtIsTreatedAsUtc()
    {
        var info = LimitInfo.FromApi("five_hour", Json("""{"utilization": 50, "resets_at": "2030-01-01T00:00:00"}"""));
        Assert.Equal(TimeSpan.Zero, info.ResetsAt.Offset - info.ResetsAt.ToUniversalTime().Offset);
        Assert.Equal(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), info.ResetsAt.ToUniversalTime());
        Assert.True(info.ResetsInSeconds > 0);
    }

    [Fact]
    public void UnknownBucketGetsGenericLabel()
    {
        var info = LimitInfo.FromApi("brand_new_bucket", Json("""{"utilization": 1, "resets_at": null}"""));
        Assert.Contains("brand_new_bucket", info.Label);
    }

    [Fact]
    public void FromApiResponseSkipsExtraUsageAndNulls()
    {
        var data = UsageData.FromApiResponse(Json("""
            {
              "five_hour": {"utilization": 12, "resets_at": "2030-01-01T00:00:00+00:00"},
              "seven_day": null,
              "extra_usage": {"foo": 1},
              "new_bucket": {"utilization": 3, "resets_at": null}
            }
            """));
        var keys = data.Limits.Select(x => x.Key).ToList();
        Assert.Contains("five_hour", keys);
        Assert.Contains("new_bucket", keys);
        Assert.DoesNotContain("extra_usage", keys);
        Assert.DoesNotContain("seven_day", keys);
    }

    [Fact]
    public void FromApiResponseSkipsMetadataObjectsWithoutUtilization()
    {
        // The live /usage response carries sibling metadata objects that are
        // not usage buckets — `spend` (added 2026-07) and `extra_usage` are
        // both JSON objects but have no numeric utilization. They must not leak
        // into the tooltip as an "Unknown (…)" bucket (regression: `spend`
        // showed up as "Unknown (spend)" behind the weekly value).
        var data = UsageData.FromApiResponse(Json("""
            {
              "five_hour": {"utilization": 69, "resets_at": null},
              "seven_day": {"utilization": 49, "resets_at": null},
              "spend": {"used": {"amount_minor": 0}, "percent": 0, "enabled": false},
              "extra_usage": {"is_enabled": false, "utilization": null}
            }
            """));
        var keys = data.Limits.Select(x => x.Key).ToList();
        Assert.Equal(["five_hour", "seven_day"], keys);
        Assert.DoesNotContain("spend", keys);
    }

    [Fact]
    public void KnownBucketsSortBeforeUnknown()
    {
        var data = UsageData.FromApiResponse(Json("""
            {
              "zz_unknown": {"utilization": 1, "resets_at": null},
              "seven_day": {"utilization": 2, "resets_at": null},
              "five_hour": {"utilization": 3, "resets_at": null}
            }
            """));
        Assert.Equal(["five_hour", "seven_day", "zz_unknown"], data.Limits.Select(x => x.Key).ToArray());
    }

    [Fact]
    public void UnknownBucketsSortDeterministically()
    {
        // Unknown buckets share the same sort rank; without an ordinal
        // tie-break their order would depend on response order and sort
        // internals, letting the widget/tooltip order jitter between polls.
        var data = UsageData.FromApiResponse(Json("""
            {
              "zzz_bucket": {"utilization": 1, "resets_at": null},
              "aaa_bucket": {"utilization": 2, "resets_at": null}
            }
            """));
        Assert.Equal(["aaa_bucket", "zzz_bucket"], data.Limits.Select(x => x.Key).ToArray());
    }

    [Fact]
    public void HighestAndSessionPercent()
    {
        var data = new UsageData { Limits = [Li("five_hour", 30), Li("seven_day", 80)] };
        Assert.Equal(80, data.HighestPercent);
        Assert.Equal(30, data.SessionPercent);
        Assert.Equal(0, new UsageData().HighestPercent);
        Assert.Null(new UsageData().SessionPercent);
    }

    [Fact]
    public void WeeklyPercentPrefersWorstWeeklyBucket()
    {
        var data = new UsageData
        {
            Limits = [Li("five_hour", 99), Li("seven_day_opus", 40), Li("seven_day_sonnet", 70)],
        };
        Assert.Equal(70, data.WeeklyPercent);
    }

    [Fact]
    public void WeeklyPercentFallsBackToNonSessionBuckets()
    {
        Assert.Equal(12, new UsageData { Limits = [Li("five_hour", 99), Li("mystery_bucket", 12)] }.WeeklyPercent);
        Assert.Null(new UsageData { Limits = [Li("five_hour", 99)] }.WeeklyPercent);
        Assert.Null(new UsageData().WeeklyPercent);
    }

    [Fact]
    public void WeeklyLimitTiesGoToDisplayOrder()
    {
        var first = Li("seven_day", 50);
        var second = Li("seven_day_opus", 50);
        Assert.Same(first, new UsageData { Limits = [Li("five_hour", 1), first, second] }.WeeklyLimit);
    }

    [Fact]
    public void WeekStartIsParsedFromTheBreakdown()
    {
        var data = UsageData.FromApiResponse(Json("""
            {
              "seven_day": {"utilization": 10, "resets_at": "2026-12-27T09:00:00+00:00"},
              "seven_day_breakdown": {"window_started_at": "2026-12-20T09:00:00Z", "rows": []}
            }
            """));
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero), data.WeekStartedAt);
        // The breakdown has no utilization: it must not become a bucket.
        Assert.Equal(["seven_day"], data.Limits.Select(x => x.Key).ToArray());
    }

    [Fact]
    public void WeekStartMissingOrBrokenIsNull()
    {
        Assert.Null(UsageData.FromApiResponse(Json("{}")).WeekStartedAt);
        Assert.Null(UsageData.FromApiResponse(Json("""{"seven_day_breakdown": {"window_started_at": "soon"}}""")).WeekStartedAt);
    }

    [Fact]
    public void ExhaustedWeeklyIsOnlyTheAllModelsBucketAt100()
    {
        var full = Li("seven_day", 100);
        Assert.Same(full, new UsageData { Limits = [Li("five_hour", 5), full] }.ExhaustedWeekly);
        Assert.Null(new UsageData { Limits = [Li("five_hour", 5), Li("seven_day", 99)] }.ExhaustedWeekly);
        // A model-specific weekly limit only blocks that model.
        Assert.Null(new UsageData { Limits = [Li("seven_day", 20), Li("seven_day_opus", 100)] }.ExhaustedWeekly);
    }

    [Theory]
    [InlineData(42 * 60, "42m")]
    [InlineData(23 * 3600 + 59 * 60, "23h 59m")]
    [InlineData(24 * 3600, "1d 0h")]
    [InlineData(2 * 86400 + 4 * 3600 + 59 * 60, "2d 4h")]
    public void FormatCountdownSwitchesToDaysFrom24Hours(double seconds, string expected)
    {
        Assert.Equal(expected, LimitInfo.FormatCountdown(seconds));
    }

    [Fact]
    public void ResetCountdownNeverEmpty()
    {
        Assert.False(string.IsNullOrEmpty(Li().ResetCountdown));
    }

    [Fact]
    public void ResetCountdownExpiredIsPlainZero()
    {
        // Callers decide what an expired window means; the countdown itself
        // must stay a duration and never a sentence fragment.
        var info = new LimitInfo
        {
            Key = "five_hour",
            Label = "x",
            Percent = 0,
            ResetsAt = DateTimeOffset.UtcNow.AddHours(-1),
        };
        Assert.Equal("0m", info.ResetCountdown);
    }

    [Fact]
    public void TooltipTextJoinsBuckets()
    {
        var data = new UsageData { Limits = [Li("five_hour", 30), Li("seven_day", 80)] };
        Assert.Equal("five_hour 30% · seven_day 80%", data.TooltipText());
        Assert.Equal("No data", new UsageData().TooltipText());
    }
}
