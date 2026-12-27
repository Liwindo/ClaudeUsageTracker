// System tray icon: weekly progress ring around a session disc, both colour-coded.
//
// Uses a WinForms NotifyIcon hosted on the WPF UI thread (the WPF dispatcher
// pumps Windows messages, which is all NotifyIcon needs). All public members
// must be called on the UI thread.

using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClaudeUsageTracker;

public sealed class TrayIcon : IDisposable
{
    private const int IconSize = 32;

    // NOTIFYICONDATAW.szTip is a fixed WCHAR[128] buffer (incl. NUL) — clip
    // to 127 chars so a long tooltip can never make a poll cycle fail.
    private const int MaxTip = 127;

    private static readonly Dictionary<string, Color> Colors = new()
    {
        ["green"] = ColorTranslator.FromHtml("#22c55e"),
        ["yellow"] = ColorTranslator.FromHtml("#eab308"),
        ["orange"] = ColorTranslator.FromHtml("#f97316"),
        ["red"] = ColorTranslator.FromHtml("#ef4444"),
        ["grey"] = ColorTranslator.FromHtml("#6b7280"),
    };

    // The unused rest of the weekly ring. Darker than "grey" (no data), so a
    // nearly empty week does not read as an error.
    private static readonly Color TrackColor = ColorTranslator.FromHtml("#4b5563");

    // The ring's fill gives up to 101 icons per colour pair; each holds a GDI
    // handle, so the cache is trimmed once it reaches this size.
    private const int MaxCachedIcons = 32;

    private readonly NotifyIcon _icon;
    private readonly Dictionary<string, Icon> _iconCache = [];

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public TrayIcon(Action onClickOpen, Action onClickRefresh, Action onSettings,
        Action onCheckUpdates, Action onReleaseNotes, Action onQuit)
    {
        var menu = new ContextMenuStrip();
        // Disabled header line — shows which version is running.
        menu.Items.Add(new ToolStripMenuItem($"Claude Usage Tracker v{UpdateCheck.CurrentVersion}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        var showHide = new ToolStripMenuItem(I18n.Tr("tray.menu.show_hide"));
        showHide.Click += (_, _) => onClickOpen();
        showHide.Font = new Font(showHide.Font, System.Drawing.FontStyle.Bold); // default item
        menu.Items.Add(showHide);
        var refresh = new ToolStripMenuItem(I18n.Tr("tray.menu.refresh"));
        refresh.Click += (_, _) => onClickRefresh();
        menu.Items.Add(refresh);
        var settings = new ToolStripMenuItem(I18n.Tr("tray.menu.settings"));
        settings.Click += (_, _) => onSettings();
        menu.Items.Add(settings);
        var checkUpdates = new ToolStripMenuItem(I18n.Tr("tray.menu.check_updates"));
        checkUpdates.Click += (_, _) => onCheckUpdates();
        menu.Items.Add(checkUpdates);
        var releaseNotes = new ToolStripMenuItem(I18n.Tr("tray.menu.release_notes"));
        releaseNotes.Click += (_, _) => onReleaseNotes();
        menu.Items.Add(releaseNotes);
        menu.Items.Add(new ToolStripSeparator());
        var viewLog = new ToolStripMenuItem(I18n.Tr("tray.menu.view_log"));
        viewLog.Click += (_, _) => ViewLog();
        menu.Items.Add(viewLog);
        var openAppData = new ToolStripMenuItem(I18n.Tr("tray.menu.open_appdata"));
        openAppData.Click += (_, _) => OpenAppData();
        menu.Items.Add(openAppData);
        menu.Items.Add(new ToolStripSeparator());
        var quit = new ToolStripMenuItem(I18n.Tr("tray.menu.quit"));
        quit.Click += (_, _) => onQuit();
        menu.Items.Add(quit);

        _icon = new NotifyIcon
        {
            Icon = GetCircleIcon("grey"),
            Text = ClipTip(I18n.Tr("tray.loading")),
            ContextMenuStrip = menu,
            Visible = false,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                onClickOpen();
        };
        // A usage notification is always about claude.ai — clicking it opens the
        // site so "limit almost full" is one click from "let me check". Balloon
        // tips surface in the Action Center on Windows 10+, so the notification
        // is not lost if it is missed live.
        _icon.BalloonTipClicked += (_, _) => OpenClaude();
    }

    private static void OpenClaude()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://claude.ai/") { UseShellExecute = true });
        }
        catch (Exception exc)
        {
            Log.Warning("tray", $"Could not open claude.ai: {exc.Message}");
        }
    }

    internal static string ClipTip(string text) =>
        text.Length <= MaxTip ? text : text[..(MaxTip - 1)] + "…";

    /// <summary>Same bands as the widget's bars (<c>WidgetWindow.PctColor</c>).
    /// Orange and red start where claude.ai itself warns (its usage <c>meter</c>:
    /// warning 75, critical 90); yellow gives an earlier hint.</summary>
    internal static string BandColor(int? percent)
    {
        if (percent is null)
            return "grey";
        if (percent >= 90)
            return "red";
        if (percent >= 75)
            return "orange";
        if (percent >= 40)
            return "yellow";
        return "green";
    }

    /// <summary>(ring, disc) colours for the tray icon (R-tray-2). The ring
    /// shows the weekly value, the disc the session value — the same values
    /// and colours as the widget's two bars. <c>Ring</c> is null when there is
    /// only one value: the icon is then a plain circle in that value's colour.
    /// Same rules as Python <c>tray._icon_colors</c>; both run the cases in
    /// python/tests/fixtures/tray_icon_cases.json.</summary>
    internal static (string? Ring, string Disc) IconColors(UsageData data)
    {
        var session = data.SessionPercent;
        var weekly = data.WeeklyPercent;
        if (session is null && weekly is null)
            return (null, "grey");
        if (session is null)
            return (null, BandColor(weekly));
        if (weekly is null)
            return (null, BandColor(session));
        // A used-up weekly limit blocks every session: a green disc would
        // claim there is room to work.
        var disc = data.ExhaustedWeekly is not null ? "red" : BandColor(session);
        return (BandColor(weekly), disc);
    }

    /// <summary>How much of the weekly ring is filled, in percent (0–100), or
    /// null when the icon has no ring (see <see cref="IconColors"/>). Same rule
    /// as Python <c>tray._ring_fill</c>; cases in tray_icon_cases.json.</summary>
    internal static int? RingFill(UsageData data)
    {
        if (data.SessionPercent is null || data.WeeklyPercent is not int weekly)
            return null;
        return Math.Clamp(weekly, 0, 100);
    }

    /// <summary>Session disc inside a weekly ring (or a plain circle when
    /// <paramref name="ringColor"/> is null) on a transparent background.
    /// Proportions of a 16 px tray icon, scaled to <see cref="IconSize"/>:
    /// 0.5 px margin, a 2 px ring, a 1 px transparent gap that keeps the two
    /// colours apart, the disc in the middle. Deliberately no percent glyph —
    /// text is unreadable at 16 px tray size (owner decision); the exact
    /// numbers live in the tooltip and the widget.
    /// The ring is a progress ring: <paramref name="fill"/> percent of it,
    /// clockwise from 12 o'clock, in <paramref name="ringColor"/>, the rest in
    /// the darker track grey, so it shows roughly how much of the week is left
    /// (owner's choice of 2026-12-27 after side-by-side tray tests; a green
    /// rest lost the used part below 40 %, where it is green too).</summary>
    internal static Bitmap RenderCircle(string? ringColor, string discColor, int fill = 100)
    {
        const float size = IconSize;
        const float margin = size / 32f;
        // Ring width: owner's choice of 2026-12-26 after three widths were
        // compared side by side in the real tray (125 % scaling = 20 px icon;
        // margin and gap unchanged). Same values in Python tray.py.
        //   0.125 of the icon: 2.5 px ring, disc ~11 px  <- kept
        //   0.175 of the icon: 3.5 px ring, disc  ~9 px  (medium)
        //   0.225 of the icon: 4.5 px ring, disc  ~7 px  (too thick: disc barely visible)
        const float ring = size * 2f / 16f;
        const float gap = size / 16f;

        var bitmap = new Bitmap(IconSize, IconSize);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        static void Circle(Graphics g, Brush brush, float inset) =>
            g.FillEllipse(brush, inset, inset, size - 2 * inset, size - 2 * inset);

        using var discBrush = new SolidBrush(Colors.GetValueOrDefault(discColor, Colors["grey"]));
        if (ringColor is null)
        {
            Circle(g, discBrush, margin);
            return bitmap;
        }

        var outer = new RectangleF(margin, margin, size - 2 * margin, size - 2 * margin);
        const float innerInset = margin + ring;
        var inner = new RectangleF(innerInset, innerInset, size - 2 * innerInset, size - 2 * innerInset);
        var used = 360f * Math.Clamp(fill, 0, 100) / 100f;
        // GDI+ angles run clockwise from 3 o'clock: -90 is 12 o'clock. The
        // used part and the track are two arcs that meet, not one drawn over
        // the other, so no track colour shows at the used arc's edges.
        RingSegment(g, outer, inner, Colors.GetValueOrDefault(ringColor, Colors["grey"]), -90f, used);
        RingSegment(g, outer, inner, TrackColor, -90f + used, 360f - used);
        Circle(g, discBrush, margin + ring + gap);
        return bitmap;
    }

    /// <summary>Fills the part of the ring between <paramref name="outer"/>
    /// and <paramref name="inner"/> that starts at <paramref name="start"/>
    /// degrees and spans <paramref name="sweep"/> degrees.</summary>
    private static void RingSegment(Graphics g, RectangleF outer, RectangleF inner,
        Color color, float start, float sweep)
    {
        if (sweep <= 0f)
            return;
        using var brush = new SolidBrush(color);
        // Alternate fill mode: for the full ring, the inner ellipse cuts a hole
        // into the outer one.
        using var path = new GraphicsPath(FillMode.Alternate);
        if (sweep >= 360f)
        {
            path.AddEllipse(outer);
            path.AddEllipse(inner);
        }
        else
        {
            path.AddArc(outer, start, sweep);
            path.AddArc(inner, start + sweep, -sweep);
            path.CloseFigure();
        }
        g.FillPath(brush, path);
    }

    /// <summary>Tray icon for one (ring, fill, disc) combination, cached.</summary>
    private Icon GetCircleIcon(string discColor, string? ringColor = null, int fill = 100)
    {
        var key = $"{ringColor}|{fill}|{discColor}";
        if (_iconCache.TryGetValue(key, out var cached))
            return cached;
        if (_iconCache.Count >= MaxCachedIcons)
            TrimIconCache();

        using var bitmap = RenderCircle(ringColor, discColor, fill);
        // Icon.FromHandle borrows the GDI handle; clone to own the resource,
        // then release the temporary handle to avoid a leak per colour change.
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            var icon = (Icon)borrowed.Clone();
            _iconCache[key] = icon;
            return icon;
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    /// <summary>Disposes every cached icon except the one on show: NotifyIcon
    /// hands that handle to the shell again when Explorer restarts.</summary>
    private void TrimIconCache()
    {
        var shown = _icon?.Icon;
        foreach (var (key, icon) in _iconCache.ToList())
        {
            if (ReferenceEquals(icon, shown))
                continue;
            icon.Dispose();
            _iconCache.Remove(key);
        }
    }

    public void Show() => _icon.Visible = true;

    /// <summary>Refresh icon colours and tooltip from fresh UsageData.</summary>
    public void Update(UsageData data)
    {
        var (ring, disc) = IconColors(data);
        _icon.Icon = GetCircleIcon(disc, ring, RingFill(data) ?? 100);
        _icon.Text = ClipTip(data.TooltipText());
    }

    /// <summary>Switch to grey icon and show the error in the tooltip.</summary>
    public void SetError(string message)
    {
        _icon.Icon = GetCircleIcon("grey");
        _icon.Text = ClipTip(I18n.Tr("tray.error", ("message", message)));
    }

    /// <summary>Show a desktop notification. A hint that it can be clicked to
    /// open claude.ai is appended so the affordance is discoverable.</summary>
    public void ShowToast(string title, string message) =>
        _icon.ShowBalloonTip(8000, title, $"{message}\n({I18n.Tr("toast.open_claude")})", ToolTipIcon.Info);

    // Both handlers run on the UI thread: an unhandled exception here (missing
    // file association, unwritable dir) would take down the whole app.
    private static void ViewLog()
    {
        try
        {
            var path = AppPaths.LogFilePath;
            if (!File.Exists(path))
            {
                // Touch an empty file so the click never appears to do nothing.
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "");
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exc)
        {
            Log.Warning("tray", $"Could not open the log file: {exc.Message}");
        }
    }

    private static void OpenAppData()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDir);
            Process.Start(new ProcessStartInfo(AppPaths.ConfigDir) { UseShellExecute = true });
        }
        catch (Exception exc)
        {
            Log.Warning("tray", $"Could not open the app-data folder: {exc.Message}");
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        foreach (var icon in _iconCache.Values)
            icon.Dispose();
        _iconCache.Clear();
    }
}
