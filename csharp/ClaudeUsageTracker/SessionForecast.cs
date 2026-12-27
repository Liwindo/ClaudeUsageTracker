// Usage forecasts: does a limit last until it resets? (R-widget-8, R-widget-9)
//
// Session: extrapolates the pace of the last WindowS seconds of polls.
// Week: extrapolates the average pace since the weekly window started.
// Both use only the data every poll already fetches — no extra request. Same
// rules as the Python variant's forecast.py; both run
// python/tests/fixtures/forecast_cases.json.
//
// Utilization arrives in whole percent, so a session pace is only trusted once
// the samples span MinSpanS. A moved resets_at means a new 5-hour window: the
// samples of the old one must not feed the new pace.
//
// The session samples survive an app restart (ToState/Restore and
// SaveState/LoadState): a file is only as useful as its newest sample is
// young, so anything older than the pace window is dropped. Same file format
// as the Python variant.

using System.IO;
using System.Text;
using System.Text.Json;

namespace ClaudeUsageTracker;

internal enum ForecastState
{
    None,     // nothing to show (measuring, at 100 %, window over, weekly limit used up)
    Lasts,    // the limit is not reached before the reset
    RunsOut,  // the limit is reached in Seconds at this pace
}

internal sealed record Forecast(ForecastState State, double Seconds = 0)
{
    public static readonly Forecast NoForecast = new(ForecastState.None);
}

/// <summary>Weekly forecast from one poll: the average pace since the window
/// started, extrapolated to the reset (R-widget-9).</summary>
internal static class WeekForecast
{
    // The week's average needs a full day, so that at least one night is in
    // it; before that a busy morning would be extrapolated to the whole week.
    internal const double MinElapsedS = 86400;

    internal static Forecast Estimate(double t, int percent, double windowStart, double resetsAt)
    {
        if (percent >= 100 || t >= resetsAt)
            return Forecast.NoForecast;
        var elapsed = t - windowStart;
        if (elapsed < MinElapsedS)
            return Forecast.NoForecast;
        if (percent <= 0)
            return new Forecast(ForecastState.Lasts);
        var seconds = (100 - percent) * elapsed / percent;
        if (t + seconds >= resetsAt)
            return new Forecast(ForecastState.Lasts);
        return new Forecast(ForecastState.RunsOut, seconds);
    }

    /// <summary>Weekly forecast for the bucket behind the widget's weekly bar.</summary>
    internal static Forecast FromData(UsageData data)
    {
        if (data.WeeklyLimit is not { } li)
            return Forecast.NoForecast;
        return Estimate(Unix(data.FetchedAt), li.Percent, Unix(data.WeekStartOf(li)), Unix(li.ResetsAt));
    }

    internal static double Unix(DateTimeOffset at) => at.ToUnixTimeMilliseconds() / 1000.0;
}

/// <summary>Keeps the samples of the current 5-hour window. One caller thread.</summary>
internal sealed class SessionForecaster
{
    internal const double WindowS = 1800;    // trailing window the pace is measured over
    internal const double MinSpanS = 600;    // shorter spans give no forecast
    internal const double NewWindowS = 600;  // resets_at moving further = new window
    internal const double ClockSkewS = 60;   // a stored sample this far ahead = clock went back
    internal const int StateVersion = 1;     // format of the stored samples

    private List<(double T, int Percent)> _samples = [];
    private double? _resetsAt;
    // Last percent of restored samples until the first live poll checks it.
    private int? _restoredPercent;

    /// <summary>Times are seconds on any common clock (the app uses Unix time).</summary>
    public Forecast Observe(double t, int percent, double resetsAt)
    {
        var newWindow = _resetsAt is not double prev
            || Math.Abs(resetsAt - prev) > NewWindowS
            || (_samples.Count > 0 && t < _samples[^1].T) // clock went back
            // Within a window usage never falls: restored samples that are
            // higher belong to another account, or the limits were reset.
            || (_restoredPercent is int restored && percent < restored);
        _restoredPercent = null;
        if (newWindow)
            _samples.Clear();
        _resetsAt = resetsAt;
        _samples.Add((t, percent));
        while (_samples[0].T < t - WindowS)
            _samples.RemoveAt(0);
        return Estimate(_samples, resetsAt);
    }

    public Forecast Observe(UsageData data)
    {
        var li = data.Limits.FirstOrDefault(l => l.Key == "five_hour");
        if (li is null)
            return Forecast.NoForecast;
        var forecast = Observe(WeekForecast.Unix(data.FetchedAt), li.Percent, WeekForecast.Unix(li.ResetsAt));
        // A used-up weekly limit freezes the session value: its flat pace
        // would read "lasts until reset" while no message is accepted at all.
        return data.ExhaustedWeekly is not null ? Forecast.NoForecast : forecast;
    }

    internal static Forecast Estimate(IReadOnlyList<(double T, int Percent)> samples, double resetsAt)
    {
        if (samples.Count == 0)
            return Forecast.NoForecast;
        var (t, p) = samples[^1];
        if (p >= 100 || t >= resetsAt)
            return Forecast.NoForecast;
        var (t0, p0) = samples[0];
        var span = t - t0;
        if (span < MinSpanS)
            return Forecast.NoForecast;
        var rise = p - p0;
        if (rise <= 0)
            return new Forecast(ForecastState.Lasts);
        var seconds = (100 - p) * span / rise;
        if (t + seconds >= resetsAt)
            return new Forecast(ForecastState.Lasts);
        return new Forecast(ForecastState.RunsOut, seconds);
    }

    /// <summary>The samples to store as JSON, or null while there are none.</summary>
    public string? ToState()
    {
        if (_resetsAt is not double resetsAt || _samples.Count == 0)
            return null;
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("version", StateVersion);
            w.WriteNumber("resets_at", resetsAt);
            w.WriteStartArray("samples");
            foreach (var (t, p) in _samples)
            {
                w.WriteStartArray();
                w.WriteNumberValue(t);
                w.WriteNumberValue(p);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Take over stored samples if they can still feed a forecast.
    /// Rejected (false) when the state is malformed, its newest sample is older
    /// than the pace window (the PC was off too long) or in the future (the
    /// clock went back), or its window is already over. The first live poll
    /// then still applies the usual window checks, plus: a lower percent than
    /// the stored one drops the samples.</summary>
    public bool Restore(JsonElement state, double now)
    {
        if (ValidSamples(state) is not { } samples)
            return false;
        var resetsAt = state.GetProperty("resets_at").GetDouble();
        var newest = samples[^1].T;
        if (newest < now - WindowS || newest > now + ClockSkewS || resetsAt <= now)
            return false;
        _samples = samples;
        _resetsAt = resetsAt;
        _restoredPercent = samples[^1].Percent;
        return true;
    }

    private static List<(double T, int Percent)>? ValidSamples(JsonElement state)
    {
        if (state.ValueKind is not JsonValueKind.Object
            || !state.TryGetProperty("version", out var version)
            || version.ValueKind is not JsonValueKind.Number
            || !version.TryGetInt32(out var v) || v != StateVersion
            || !state.TryGetProperty("resets_at", out var resetsAt)
            || resetsAt.ValueKind is not JsonValueKind.Number
            || !state.TryGetProperty("samples", out var raw)
            || raw.ValueKind is not JsonValueKind.Array
            || raw.GetArrayLength() == 0)
            return null;
        var samples = new List<(double T, int Percent)>();
        foreach (var item in raw.EnumerateArray())
        {
            if (item.ValueKind is not JsonValueKind.Array || item.GetArrayLength() != 2
                || item[0].ValueKind is not JsonValueKind.Number
                || item[1].ValueKind is not JsonValueKind.Number
                || !item[1].TryGetInt32(out var p) || p is < 0 or > 100)
                return null;
            var t = item[0].GetDouble();
            if (!double.IsFinite(t) || (samples.Count > 0 && t < samples[^1].T))
                return null;
            samples.Add((t, p));
        }
        return samples;
    }

    /// <summary>The stored state, or a Null element if there is none or it
    /// cannot be read.</summary>
    public static JsonElement LoadState(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            return doc.RootElement.Clone();
        }
        catch (Exception exc) when (exc is FileNotFoundException or DirectoryNotFoundException)
        {
            return default;
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning("forecast", $"Ignoring unreadable forecast file {path}: {exc.Message}");
            return default;
        }
    }

    /// <summary>Write the state atomically (temp file, then replace), so a
    /// crash or power cut never leaves half a file. Failures are logged,
    /// never thrown.</summary>
    public static void SaveState(string path, string? state)
    {
        if (state is null)
            return;
        var tmp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(tmp, state, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            Log.Warning("forecast", $"Could not save forecast file {path}: {exc.Message}");
        }
    }
}
