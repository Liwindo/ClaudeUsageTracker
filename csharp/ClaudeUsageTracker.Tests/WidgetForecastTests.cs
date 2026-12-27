// Session forecast in the widget (REQUIREMENTS.md R-widget-8): after the
// session label, in full or not at all. Mirrors python/tests/test_widget_forecast.py.
// Whether the text fits is real font measurement, so the widget is shown
// (fully transparent, nothing ever saved) on an STA thread.

using System.Runtime.ExceptionServices;
using Xunit;

namespace ClaudeUsageTracker.Tests;

public class WidgetForecastTests
{
    // The longest countdown a runs-out forecast can show inside a 5 h window.
    private static readonly Forecast Longest = new(ForecastState.RunsOut, 4 * 3600 + 59 * 60);
    private static readonly Forecast Lasts = new(ForecastState.Lasts);

    private static void OnSta(string language, Action<WidgetWindow> test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                I18n.Init(language);
                var widget = new WidgetWindow(() => { }, () => { }, () => { })
                {
                    Opacity = 0,
                    ShowActivated = false,
                };
                try
                {
                    widget.Show();
                    widget.Width = 256;
                    widget.UpdateLayout();
                    test(widget);
                }
                finally
                {
                    widget.Close();
                }
            }
            catch (Exception exc)
            {
                failure = ExceptionDispatchInfo.Capture(exc);
            }
            finally
            {
                I18n.Init("en");
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static UsageData Data(int percent)
    {
        var now = DateTimeOffset.UtcNow;
        return new UsageData
        {
            Limits =
            [
                new LimitInfo { Key = "five_hour", Label = "s", Percent = percent, ResetsAt = now.AddMinutes(299) },
                new LimitInfo { Key = "seven_day", Label = "w", Percent = 100, ResetsAt = now.AddDays(3) },
            ],
        };
    }

    private static void Apply(WidgetWindow w, int percent, Forecast forecast)
    {
        w.ApplyData(Data(percent), forecast);
        w.UpdateLayout();
    }

    public static IEnumerable<object[]> LanguagesAndForecasts =>
        I18n.AvailableLanguages.Order().SelectMany(lang =>
            new[] { new object[] { lang, "runs_out" }, new object[] { lang, "lasts" } });

    [Theory]
    [MemberData(nameof(LanguagesAndForecasts))]
    public void LongestForecastFitsTheDefaultWidth(string language, string kind) => OnSta(language, w =>
    {
        var forecast = kind == "runs_out" ? Longest : Lasts;
        Apply(w, 99, forecast);
        Assert.False(string.IsNullOrEmpty(w.ShownForecast),
            $"{language}: '{WidgetWindow.ForecastText(forecast).Text}' does not fit");
    });

    [Fact]
    public void RunsOutTextAndColour() => OnSta("en", w =>
    {
        Apply(w, 50, new Forecast(ForecastState.RunsOut, 4800));
        Assert.Equal(" · limit in 1h 20m", w.ShownForecast);
        Assert.Equal(WidgetWindow.WarnColor, w.ShownForecastColor);
    });

    [Fact]
    public void LastsTextAndColour() => OnSta("de", w =>
    {
        Apply(w, 50, Lasts);
        Assert.Equal(" · reicht bis Reset", w.ShownForecast);
        Assert.Equal(WidgetWindow.Dim, w.ShownForecastColor);
    });

    [Fact]
    public void NoForecastShowsNothing() => OnSta("en", w =>
    {
        Apply(w, 50, Forecast.NoForecast);
        Assert.Equal("", w.ShownForecast);
    });

    [Fact]
    public void TooNarrowHidesInsteadOfClippingAndComesBack() => OnSta("en", w =>
    {
        Apply(w, 50, Longest);
        Assert.NotEqual("", w.ShownForecast);
        w.Width = 150;
        w.UpdateLayout();
        Assert.Equal("", w.ShownForecast);
        w.Width = 256;
        w.UpdateLayout();
        Assert.NotEqual("", w.ShownForecast);
    });

    [Fact]
    public void ErrorClearsTheForecast() => OnSta("en", w =>
    {
        Apply(w, 50, Lasts);
        w.ApplyError("Network error fetching usage: timeout");
        w.UpdateLayout();
        Assert.Equal("", w.ShownForecast);
    });

    // ── Weekly forecast after the weekly label (R-widget-9) ─────────────────

    // The longest countdown a weekly runs-out forecast can show: it needs a
    // full day of the week, so less than six days remain.
    private static readonly Forecast WeekLongest = new(ForecastState.RunsOut, 5 * 86400 + 23 * 3600);

    private static UsageData WeekData(int percent, double daysIn)
    {
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(-daysIn);
        return new UsageData
        {
            FetchedAt = now,
            WeekStartedAt = start,
            Limits =
            [
                new LimitInfo { Key = "five_hour", Label = "s", Percent = 10, ResetsAt = now.AddHours(3) },
                new LimitInfo { Key = "seven_day", Label = "w", Percent = percent, ResetsAt = start.AddDays(7) },
            ],
        };
    }

    [Theory]
    [MemberData(nameof(LanguagesAndForecasts))]
    public void LongestWeekForecastFitsTheDefaultWidth(string language, string kind) => OnSta(language, w =>
    {
        var week = kind == "runs_out" ? WeekLongest : Lasts;
        w.ApplyData(WeekData(99, 3), Forecast.NoForecast, week);
        w.UpdateLayout();
        Assert.False(string.IsNullOrEmpty(w.ShownWeekForecast),
            $"{language}: '{WidgetWindow.ForecastText(week).Text}' does not fit");
    });

    [Fact]
    public void WeekForecastComesFromTheData() => OnSta("en", w =>
    {
        w.ApplyData(WeekData(60, 2), Forecast.NoForecast);
        w.UpdateLayout();
        Assert.Equal(" · limit in 1d 8h", w.ShownWeekForecast);
        Assert.Equal(WidgetWindow.WarnColor, w.ShownWeekForecastColor);
    });

    [Fact]
    public void WeekForecastWaitsForAFullDay() => OnSta("en", w =>
    {
        w.ApplyData(WeekData(30, 0.5), Forecast.NoForecast);
        w.UpdateLayout();
        Assert.Equal("", w.ShownWeekForecast);
    });

    // ── Footer while the week is used up (R-widget-5) ───────────────────────

    [Fact]
    public void WeekUsedUpFooterCountsDownToTheWeeklyReset() => OnSta("en", w =>
    {
        Apply(w, 40, Forecast.NoForecast);   // seven_day at 100 %, resets in 3 days
        Assert.StartsWith("Weekly limit reached · reset 2d 23h", w.ShownFooter);
        Assert.Equal("", w.ShownWeekForecast); // no weekly forecast at 100 %
    });

    [Fact]
    public void WeekUsedUpFooterIgnoresModelSpecificBuckets() => OnSta("en", w =>
    {
        var now = DateTimeOffset.UtcNow;
        w.ApplyData(new UsageData
        {
            Limits =
            [
                new LimitInfo { Key = "five_hour", Label = "s", Percent = 40, ResetsAt = now.AddHours(2) },
                new LimitInfo { Key = "seven_day", Label = "w", Percent = 20, ResetsAt = now.AddDays(3) },
                new LimitInfo { Key = "seven_day_opus", Label = "o", Percent = 100, ResetsAt = now.AddDays(3) },
            ],
        }, Forecast.NoForecast);
        Assert.StartsWith("reset 1h 59m", w.ShownFooter);
    });

    [Fact]
    public void ErrorClearsTheWeekForecast() => OnSta("en", w =>
    {
        w.ApplyData(WeekData(60, 2), Forecast.NoForecast);
        w.ApplyError("Network error fetching usage: timeout");
        w.UpdateLayout();
        Assert.Equal("", w.ShownWeekForecast);
    });
}
