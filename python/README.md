# Claude Usage Tracker — Python variant

![Python](https://img.shields.io/badge/python-3.14-3776AB?logo=python&logoColor=white)

<p align="center">
  <img src="../docs/screenshot.png" alt="Claude Usage Tracker widget showing the claude.ai session and weekly usage limits" width="300">
</p>

The original Python/tkinter build of the tracker: a lightweight Windows system-tray app that tracks your [claude.ai](https://claude.ai) **usage limits** — your **session (5-hour)** and **weekly** rate limits, for Claude Pro, Max, and Ultra plans — at a glance. These are the same limits your [Claude Code](https://claude.com/product/claude-code) usage counts against, so the tracker shows how much is left for both. A colour-coded tray icon and an optional floating widget update automatically in the background. The interface is available in 9 languages and follows your Windows display language automatically.

Not sure which variant you want? See ["Which version is for me?"](../README.md#which-version-is-for-me) in the repository README.

> **Disclaimer:** This tool uses internal, undocumented claude.ai API endpoints. It may break without notice. This project is not affiliated with or endorsed by Anthropic.

## Quick start

### Option A — Download the EXE (no Python required)

1. Download `ClaudeUsageTracker.exe` from the [latest release](https://github.com/Liwindo/ClaudeUsageTracker/releases/latest)
2. Double-click it — it starts in the system tray

### Option B — Build from source

Install [uv](https://docs.astral.sh/uv/), clone the repo, and run `build_exe.bat` in this `python/` directory. The script handles everything; the EXE ends up in `python\dist\ClaudeUsageTracker.exe`.

## How it works

The tool reads your existing claude.ai session cookies directly from Firefox's cookie database — read-only, no file copy, **no passwords, no manual exports, no stored credentials** — and polls claude.ai's internal `/usage` endpoint every 30 seconds (configurable). Firefox does not need to be open while the tool is running.

Once per app start it also asks the GitHub API whether a newer release exists; if so, a dialog lists every version since yours with its release notes (loaded live from GitHub) and offers to open the release page, skip that release permanently, or cancel (ask again next start). Disable with `update_check = false`. **Release notes** in the tray menu opens the same dialog read-only at any time: every version with its notes, yours selected. Only one instance can run at a time — starting the EXE again just shows a hint.

**Why Firefox only?** Since Chrome 127, Chromium browsers encrypt cookies with App-Bound Encryption — only the browser itself can decrypt them, and there is no user-space workaround. Firefox stores cookies unencrypted in SQLite, making it the only reliably supported browser.

## Requirements

- Windows 10/11
- **Firefox** (Mozilla build), logged in to claude.ai. Forks such as LibreWolf, Floorp, or Waterfox use different `AppData` paths and are not auto-detected — point `firefox_profile_path` at the fork's profile if you want to try them.
- [uv](https://docs.astral.sh/uv/) *(only if building from source)*. It downloads the pinned Python itself (`.python-version`, currently 3.14); a Python installed on your PC is not used, because claude.ai's Cloudflare check reacts to the exact Python build.

## Tray icon & widget

The tray icon shows both limits at once: the **outer ring** fills up clockwise from the top with your **weekly** usage (the dark grey rest is what is left), the **centre** shows your **session (5-hour)** usage. Both use the same colours as the widget's two bars:

| Colour | Usage |
| --- | --- |
| 🟢 Green | Below 40% |
| 🟡 Yellow | 40–74% |
| 🟠 Orange | 75–89% |
| 🔴 Red | 90%+ |
| ⚫ Grey | Whole icon: no data / error |

Orange and red start where claude.ai itself warns (75% and 90%). When the weekly limit is used up, the ring is full and the centre turns red as well: no session can be used until the weekly reset.

Left-click the tray icon to show or hide the widget; right-click for **Refresh now**, **Check for updates**, **Release notes**, **View log file**, **Open app data folder**, and **Quit**.

The always-on-top widget shows:

- **Session %** with a forecast behind the label: *"· lasts until reset"*, or *"· limit in 1h 20m"* in orange when your pace of the last 30 minutes would use up the limit before the reset. Nothing is shown during the first 10 minutes of data. The data survives a restart of the app or the PC as long as it is less than 30 minutes old.
- **Weekly %** with the same kind of forecast, from your average pace since the week started. It appears from the second day of the week on, so that a night is in the average.
- A **reset countdown** whose dot colour indicates how soon the session limit refreshes (🟢 < 15 min · 🟡 15–30 · 🟠 30–90 · 🔴 > 90). While the weekly limit is used up, the footer reads *"Weekly limit reached · reset 2d 4h"* instead.

Hover to reveal refresh / minimise / quit buttons, drag anywhere to move, resize via the bottom-right grip — position, size, and minimised state are remembered between sessions. When a poll fails, the footer shows a short message (e.g. *"Session expired — open claude.ai in Firefox"*); hovering over it reveals the full error and the log file path.

## Configuration

The config file is created automatically on first run at:

```text
%APPDATA%\claude-usage-monitor\config.toml
```

It always contains **every** available option with its default value. When an update introduces a new option, it is appended to your existing file automatically on the next start — you only ever change values, never add keys.

```toml
# How often to poll claude.ai (seconds). Default: 30.
poll_interval_seconds = 30

# Percent thresholds that trigger a desktop notification.
notification_thresholds = [80, 95]

# Log level: DEBUG, INFO, WARNING, ERROR.
# Note: from INFO on, app.log records each request URL, which contains your
# organisation UUID; at DEBUG the full claude.ai /usage response (bucket data)
# is written too. Keep WARNING unless you're actively debugging, and review
# the log before sharing it.
log_level = "WARNING"

# Override the Firefox profile directory (leave empty for auto-detection), e.g.
# "C:\\Users\\You\\AppData\\Roaming\\Mozilla\\Firefox\\Profiles\\abc.default-release"
firefox_profile_path = ""

# Override the User-Agent sent to claude.ai (leave empty for the built-in
# default). Set this to your installed Firefox's User-Agent if Cloudflare
# starts blocking requests after a browser update — find yours at
# about:support → "User Agent".
user_agent = ""

# Check GitHub once per app start for a newer release. If one is found, a
# dialog shows what changed since your version and offers to open the
# release page, skip that release, or cancel. Set to false to turn this
# automatic check off; GitHub is then only asked when you choose
# "Check for updates" or "Release notes" in the tray menu.
update_check = true

# Set automatically by the update dialog's "Skip version" button; that
# release is never offered again. Clear it to re-enable the dialog.
skip_update_version = ""

# Start with Windows (current user). Only effective for the packaged EXE;
# the registry entry is kept in sync with this value on every start.
autostart = false

# UI language. "auto" follows the Windows display language; or set one of
# "en", "de", "es", "fr", "it", "nl", "pl", "pt", "ru" explicitly. Unknown
# values fall back to English. Takes effect on the next app start.
language = "auto"
```

## Development

```bash
uv sync --extra dev
uv run pytest          # run the test suite
start.bat              # run from source (no console window)
build_exe.bat          # incremental EXE build (~10 s with cache)
build_exe_clean.bat    # clean rebuild from scratch (~30 s)
```

CI runs the tests on every push and pull request. Releases are made by CI (the `release.yml` workflow): it builds both variants and creates a **draft** GitHub release, using the matching section of [CHANGELOG.md](../CHANGELOG.md) as release notes — the release fails if that section is missing. The draft becomes public only after the maintainer signs it locally (see [csharp/README.md](../csharp/README.md), "Secure in-app updates & release signing").

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| Grey icon / "No claude.ai cookies found" | Log in to [claude.ai](https://claude.ai) in Firefox, then right-click the tray icon → **Refresh now**. |
| "Session expired" or 403 after a while | The Cloudflare `cf_clearance` cookie is stale. Open claude.ai in Firefox, navigate briefly, then **Refresh now**. |
| "Firefox profiles.ini not found" | Launch Firefox once and log in to claude.ai, then restart this tool. |
| Usage numbers seem wrong | Anthropic's internal bucket names (e.g. `seven_day_omelette`) are mapped to labels best-effort. Open an issue if you can confirm the correct mapping for your plan. |

## Privacy

- Outbound traffic is limited to HTTPS requests to `claude.ai` (the same ones your browser already makes) and, unless `update_check = false`, a single anonymous version lookup to `api.github.com` per app start, plus, only when a newer version exists, one more to the same host for its release notes. Choosing **Check for updates** or **Release notes** in the tray menu makes these requests on demand. No cookies or usage data ever leave your machine; no telemetry.
- Cookies are read read-only from the Firefox database into memory for each poll and are never written to any other file.
- The session forecast keeps the polls of the last 30 minutes (times and percentages only) in `forecast.json` in the app data folder, so it survives a restart.

## Project structure

```text
src/claude_usage_monitor/
├── __main__.py          Entry point
├── app.py               Orchestration (threads, callbacks)
├── config.py            TOML config, OS paths
├── firefox_cookies.py   Read cookies.sqlite from Firefox (read-only, no copy)
├── client.py            httpx calls to claude.ai (⚠ reverse-engineered)
├── models.py            UsageData / LimitInfo dataclasses
├── forecast.py          Session and weekly forecasts: does the limit last until the reset?
├── poller.py            Background polling thread
├── tray.py              pystray icon: weekly progress ring around the session disc
├── widget.py            Persistent always-on-top tkinter widget
├── notifications.py     Desktop notification throttling
├── update_check.py      GitHub release check (startup + manual) and release history
├── release_notes.py     Release notes for the update dialog (untrusted Markdown → plain text)
├── update_dialog.py     The update dialog (version list + notes; also the release-notes view)
├── autostart.py         HKCU Run-key sync for "start with Windows"
├── i18n.py              Translation lookup + Windows language detection
├── locales/             Translation catalogs (one file per language)
└── assets/              Application icons (logo.png, logo.ico; logo_tile.png for the update dialog)
```

Tests live in `tests/`; CI and release workflows in `../.github/workflows/`. The locale catalogs under `locales/` are the single source for BOTH variants' translations — `scripts/export_locales.py --check` (repo root) fails CI if the C# catalogs drift.

## License

MIT
