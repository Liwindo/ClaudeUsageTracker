// Tray icon colours and drawing (REQUIREMENTS.md R-tray-2). The colour cases
// live in python/tests/fixtures/tray_icon_cases.json (linked into this
// project), which the Python suite runs as well, so both variants agree.

using System.IO;
using System.Text.Json;
using Xunit;
using DrawingColor = System.Drawing.Color;

namespace ClaudeUsageTracker.Tests;

public class TrayIconTests
{
    private static readonly JsonElement Cases = JsonDocument.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tray_icon_cases.json")))
        .RootElement.GetProperty("cases");

    public static IEnumerable<object[]> CaseNames =>
        Cases.EnumerateArray().Select(c => new object[] { c.GetProperty("name").GetString()! });

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void SharedCase(string name)
    {
        var c = Cases.EnumerateArray().Single(x => x.GetProperty("name").GetString() == name);
        var now = DateTimeOffset.UtcNow;
        var data = new UsageData
        {
            Limits = c.GetProperty("limits").EnumerateArray()
                .Select(l => new LimitInfo
                {
                    Key = l[0].GetString()!,
                    Label = l[0].GetString()!,
                    Percent = l[1].GetInt32(),
                    ResetsAt = now,
                })
                .ToList(),
        };
        var ring = c.GetProperty("ring");
        var expected = (ring.ValueKind is JsonValueKind.Null ? null : ring.GetString(),
            c.GetProperty("disc").GetString()!);
        Assert.Equal(expected, TrayIcon.IconColors(data));
        var fill = c.GetProperty("fill");
        Assert.Equal(fill.ValueKind is JsonValueKind.Null ? null : fill.GetInt32(), TrayIcon.RingFill(data));
    }

    // Sample points on the middle row of the 32 px bitmap: the ring spans
    // 1..5 px from the left edge, the gap 5..7, the disc starts at 7.
    private const int Mid = 16;
    private const int RingX = 3;
    private const int GapX = 5;

    private static void AssertColor(string hex, DrawingColor actual)
    {
        var expected = System.Drawing.ColorTranslator.FromHtml(hex);
        Assert.Equal((255, expected.R, expected.G, expected.B), (actual.A, actual.R, actual.G, actual.B));
    }

    [Fact]
    public void IconDrawsRingGapAndDisc()
    {
        using var bitmap = TrayIcon.RenderCircle("red", "green");
        Assert.Equal(32, bitmap.Width);
        AssertColor("#22c55e", bitmap.GetPixel(Mid, Mid));             // disc
        AssertColor("#ef4444", bitmap.GetPixel(RingX, Mid));           // ring, left
        AssertColor("#ef4444", bitmap.GetPixel(31 - RingX, Mid));      // ring, right
        Assert.True(bitmap.GetPixel(GapX, Mid).A < 40, "gap must stay transparent");
        Assert.Equal(0, bitmap.GetPixel(0, 0).A);                      // corner
    }

    // Points on the ring's middle radius: right and left on the middle row,
    // and the two right-hand diagonals (45° above and below 3 o'clock).
    private static readonly (int X, int Y) Right = (31 - RingX, Mid);
    private static readonly (int X, int Y) Left = (RingX, Mid);
    private static readonly (int X, int Y) UpperRight = (25, 7);
    private static readonly (int X, int Y) LowerRight = (25, 25);

    public static IEnumerable<object[]> FillCases =>
    [
        [0, Array.Empty<string>(), new[] { "UpperRight", "Right", "LowerRight", "Left" }],
        [25, new[] { "UpperRight" }, new[] { "LowerRight", "Left" }],
        [50, new[] { "UpperRight", "Right", "LowerRight" }, new[] { "Left" }],
        [100, new[] { "UpperRight", "Right", "LowerRight", "Left" }, Array.Empty<string>()],
    ];

    private static (int X, int Y) Point(string name) => name switch
    {
        "Right" => Right,
        "Left" => Left,
        "UpperRight" => UpperRight,
        _ => LowerRight,
    };

    [Theory]
    [MemberData(nameof(FillCases))]
    public void RingFillsClockwiseFromTheTop(int fill, string[] used, string[] track)
    {
        using var bitmap = TrayIcon.RenderCircle("yellow", "green", fill);
        foreach (var (x, y) in used.Select(Point))
            AssertColor("#eab308", bitmap.GetPixel(x, y));
        foreach (var (x, y) in track.Select(Point))
            AssertColor("#4b5563", bitmap.GetPixel(x, y));
        AssertColor("#22c55e", bitmap.GetPixel(Mid, Mid));
    }

    [Fact]
    public void IconWithoutRingIsAPlainCircle()
    {
        using var bitmap = TrayIcon.RenderCircle(null, "grey");
        foreach (var x in new[] { RingX, GapX, Mid })
            AssertColor("#6b7280", bitmap.GetPixel(x, Mid));
    }
}
