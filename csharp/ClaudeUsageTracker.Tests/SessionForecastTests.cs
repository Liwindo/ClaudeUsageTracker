// Session forecast (REQUIREMENTS.md R-widget-8). The cases live in
// python/tests/fixtures/forecast_cases.json (linked into this project), which
// the Python suite runs as well, so both variants forecast the same.

using System.IO;
using System.Text.Json;
using Xunit;

namespace ClaudeUsageTracker.Tests;

public class SessionForecastTests
{
    private static readonly JsonElement Fixture = JsonDocument.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "forecast_cases.json")))
        .RootElement;

    private static IEnumerable<object[]> Names(string group) =>
        Fixture.GetProperty(group).EnumerateArray().Select(c => new object[] { c.GetProperty("name").GetString()! });

    private static JsonElement Case(string group, string name) =>
        Fixture.GetProperty(group).EnumerateArray().Single(x => x.GetProperty("name").GetString() == name);

    public static IEnumerable<object[]> CaseNames => Names("cases");
    public static IEnumerable<object[]> WeekCaseNames => Names("week_cases");
    public static IEnumerable<object[]> RestoreCaseNames => Names("restore_cases");

    private static void AssertExpect(JsonElement expect, Forecast result)
    {
        var state = expect.GetProperty("state").GetString() switch
        {
            "none" => ForecastState.None,
            "lasts" => ForecastState.Lasts,
            "runs_out" => ForecastState.RunsOut,
            var other => throw new InvalidDataException(other),
        };
        Assert.Equal(state, result.State);
        if (state == ForecastState.RunsOut)
            Assert.Equal(expect.GetProperty("seconds").GetDouble(), result.Seconds, 6);
    }

    private static Forecast Feed(SessionForecaster fc, JsonElement c)
    {
        Forecast? result = null;
        foreach (var obs in c.GetProperty("obs").EnumerateArray())
            result = fc.Observe(obs[0].GetDouble(), obs[1].GetInt32(), obs[2].GetDouble());
        return result!;
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void SharedCase(string name)
    {
        var c = Case("cases", name);
        AssertExpect(c.GetProperty("expect"), Feed(new SessionForecaster(), c));
    }

    [Theory]
    [MemberData(nameof(WeekCaseNames))]
    public void SharedWeekCase(string name)
    {
        var c = Case("week_cases", name);
        var p = c.GetProperty("poll");
        var result = WeekForecast.Estimate(p[0].GetDouble(), p[1].GetInt32(), p[2].GetDouble(), p[3].GetDouble());
        AssertExpect(c.GetProperty("expect"), result);
    }

    [Theory]
    [MemberData(nameof(RestoreCaseNames))]
    public void SharedRestoreCase(string name)
    {
        var c = Case("restore_cases", name);
        var fc = new SessionForecaster();
        fc.Restore(c.GetProperty("state"), c.GetProperty("now").GetDouble());
        AssertExpect(c.GetProperty("expect"), Feed(fc, c));
    }

    [Fact]
    public void WeekForecastUsesTheWindowStartFromTheResponse()
    {
        var start = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var at = start.AddDays(2);
        var data = new UsageData
        {
            FetchedAt = at,
            WeekStartedAt = start,
            Limits =
            [
                new LimitInfo { Key = "five_hour", Label = "s", Percent = 10, ResetsAt = at.AddHours(3) },
                new LimitInfo { Key = "seven_day", Label = "w", Percent = 60, ResetsAt = start.AddDays(7) },
            ],
        };
        var result = WeekForecast.FromData(data);
        Assert.Equal(ForecastState.RunsOut, result.State);
        Assert.Equal(115200, result.Seconds, 6); // 40 % left at 30 %/day
    }

    [Fact]
    public void WeekForecastFallsBackToSevenDaysBeforeTheReset()
    {
        var reset = new DateTimeOffset(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);
        var data = new UsageData
        {
            FetchedAt = reset.AddDays(-5), // two days into the week
            Limits = [new LimitInfo { Key = "seven_day", Label = "w", Percent = 60, ResetsAt = reset }],
        };
        Assert.Equal(115200, WeekForecast.FromData(data).Seconds, 6);
    }

    [Fact]
    public void WeekForecastWithoutWeeklyBucketIsNone()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var data = new UsageData
        {
            FetchedAt = now,
            Limits = [new LimitInfo { Key = "five_hour", Label = "s", Percent = 10, ResetsAt = now }],
        };
        Assert.Equal(ForecastState.None, WeekForecast.FromData(data).State);
    }

    [Fact]
    public void StateRoundTripsThroughTheFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cut-forecast-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "sub", "forecast.json");
            var fc = new SessionForecaster();
            fc.Observe(1000, 10, 9000);
            fc.Observe(1600, 20, 9000);
            SessionForecaster.SaveState(path, fc.ToState());
            Assert.False(File.Exists(path + ".tmp"));

            var restored = new SessionForecaster();
            Assert.True(restored.Restore(SessionForecaster.LoadState(path), 1700));
            Assert.Equal(fc.ToState(), restored.ToState());
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void NothingToSaveWritesNoFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "cut-forecast-" + Guid.NewGuid().ToString("N") + ".json");
        SessionForecaster.SaveState(path, new SessionForecaster().ToState());
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void MissingOrCorruptFileIsRejected()
    {
        var path = Path.Combine(Path.GetTempPath(), "cut-forecast-" + Guid.NewGuid().ToString("N") + ".json");
        Assert.False(new SessionForecaster().Restore(SessionForecaster.LoadState(path), 0));
        try
        {
            File.WriteAllText(path, "{not json");
            Assert.False(new SessionForecaster().Restore(SessionForecaster.LoadState(path), 0));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static UsageData Data(DateTimeOffset at, int percent, DateTimeOffset resetsAt, string key = "five_hour") =>
        new()
        {
            FetchedAt = at,
            Limits = [new LimitInfo { Key = key, Label = "x", Percent = percent, ResetsAt = resetsAt }],
        };

    [Fact]
    public void ObserveDataUsesTheSessionBucketAndFetchTime()
    {
        var start = new DateTimeOffset(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        var reset = start.AddHours(4);
        var fc = new SessionForecaster();
        fc.Observe(Data(start, 10, reset));
        var result = fc.Observe(Data(start.AddMinutes(10), 20, reset));
        Assert.Equal(ForecastState.RunsOut, result.State);
        Assert.Equal(4800, result.Seconds, 6); // 80 % left at 1 %/min
    }

    [Fact]
    public void WithoutSessionBucketThereIsNoForecast()
    {
        var now = new DateTimeOffset(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        var fc = new SessionForecaster();
        Assert.Equal(ForecastState.None, fc.Observe(Data(now, 50, now.AddDays(2), "seven_day")).State);
    }

    [Fact]
    public void UsedUpWeekShowsNoForecast()
    {
        // The session value freezes once the week is used up; its flat pace
        // must not read "lasts until reset" while no message is accepted.
        var start = new DateTimeOffset(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        var reset = start.AddHours(2);
        var weekReset = start.AddDays(3);
        var fc = new SessionForecaster();
        Forecast? result = null;
        for (var i = 0; i < 25; i++)
        {
            var data = Data(start.AddSeconds(30 * i), 40, reset);
            data.Limits.Add(new LimitInfo { Key = "seven_day", Label = "x", Percent = 100, ResetsAt = weekReset });
            result = fc.Observe(data);
        }
        Assert.Equal(ForecastState.None, result!.State);
    }

    [Fact]
    public void IdleSessionLastsAfterMeasuring()
    {
        var start = new DateTimeOffset(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        var reset = start.AddHours(2);
        var fc = new SessionForecaster();
        var states = Enumerable.Range(0, 25)
            .Select(i => fc.Observe(Data(start.AddSeconds(30 * i), 40, reset)).State)
            .ToList();
        Assert.All(states.Take(20), s => Assert.Equal(ForecastState.None, s)); // first 10 min
        Assert.All(states.Skip(20), s => Assert.Equal(ForecastState.Lasts, s));
    }
}
