# Changelog

User-facing changes per release. The release workflow publishes the matching
section as the GitHub release notes — **a release without an entry here fails**.

This file records *what changed for users*. The behavioural contract both variants
must satisfy — the invariants a fix establishes — lives in
[REQUIREMENTS.md](REQUIREMENTS.md); update it alongside any behavioural change.

## 2.4.0 — 2026-12-27

The tray icon now shows the weekly limit too, the widget forecasts the weekly limit, and the session forecast survives a restart. Plus updated components with their security fixes.

### ✨ New features

- **The tray icon shows both limits.** Its outer ring fills up clockwise from the top with your weekly usage, with the grey rest showing what is left. Its centre shows your session usage. Both use the same colours as the widget's two bars. Before, the icon followed only the session limit and stayed green even when the weekly limit was used up. When the weekly limit is used up, the ring is full and the centre turns red as well.
- **Forecast for the weekly limit.** Behind the weekly label the widget now shows whether the weekly limit lasts until it resets, or when you would hit it at your average pace since the week started. It appears from the second day of the week on.
- **The session forecast survives a restart.** After restarting the app or the PC it is back right away instead of after 10 minutes, as long as its data is less than 30 minutes old.

### 💄 UI

- **Colours follow claude.ai's own warnings:** orange from 75% (was 60%) and red from 90% (was 85%), in the tray icon and in the widget's bars. Yellow still starts at 40%.
- **While the weekly limit is used up**, the widget's footer counts down to the weekly reset (*"Weekly limit reached · reset 2d 4h"*) instead of showing the session countdown or *"Waiting for first message"*, and the session forecast is hidden: claude.ai accepts no message until then.

### 🔒 Security / hardening

- **The Python version is now built with Python 3.14.11 (was 3.14.10).** This security release fixes, among others, flaws in `http.cookiejar` (an unrelated site could delete a stored cookie) and `http.cookies`, in the bundled XML parser libexpat and in the extraction of archives on Windows, and it ships OpenSSL 3.5.10. Before the switch, a real request confirmed that claude.ai still accepts connections made with the new version (see 1.5.1 for why this is checked).
- **Updated bundled libraries in the C# version:** Microsoft.Data.Sqlite 11.0.1 and Tomlyn 2.11.6.

## 2.3.4 — 2026-12-13

A maintenance release: no new features and no change in behaviour, only updated components with their security fixes.

### 🔒 Security / hardening

- **The portable C# version now ships the current .NET runtime (10.0.16, was 10.0.15).** It contains Microsoft's security fixes of 8 December 2026; GitHub rates six of them, which affect the runtime bundled in 2.3.3, as critical or high (remote code execution in the QUIC network stack and in the runtime, and denial of service). The installer version uses the .NET Desktop Runtime installed on your PC instead; keep that up to date through Windows Update or [Microsoft's download page](https://dotnet.microsoft.com/download/dotnet/10.0).
- **Updated bundled libraries.** C# version: System.Net.Http.WinHttpHandler 11.0.1 (fixes an information-disclosure flaw in the 10.0.15 that 2.3.3 shipped) and Microsoft.Data.Sqlite 11.0.0. Python version: the HTTP library httpx 0.29.0.

## 2.3.3 — 2026-11-15

A maintenance release: no new features and no change in behaviour, only updated components with their security fixes.

### 🔒 Security / hardening

- **The portable C# version now ships the current .NET runtime (10.0.15, was 10.0.14).** It contains Microsoft's security fixes of 10 November 2026; GitHub rates five of them, which affect the runtime bundled in 2.3.2, as high (remote code execution). The installer version uses the .NET Desktop Runtime installed on your PC instead; keep that up to date through Windows Update or [Microsoft's download page](https://dotnet.microsoft.com/download/dotnet/10.0).
- **Updated bundled libraries.** C# version: Microsoft.Data.Sqlite and System.Net.Http.WinHttpHandler 10.0.15, Tomlyn 2.11.1. Python version: the time zone data tzdata 2026.6.

## 2.3.2 — 2026-10-27

A maintenance release: no new features and no change in behaviour, only updated components with their security fixes.

### 🔒 Security / hardening

- **The Python version no longer trusts the certificate authorities of eMudhra (emSign).** After a security incident at that certificate authority, its root certificates were removed from certifi, the list of trusted certificate authorities the Python version uses for its HTTPS connections. The app now ships certifi 2026.10.19 (was 2026.4.22). The C# version uses the Windows certificate store and is not affected.
- **The Python version is now built with Python 3.14.10 (was 3.14.8).** This security release distrusts the compromised eMudhra intermediate certificates in the `ssl` module and fixes issues in `tarfile` and `http.cookiejar`. Before the switch, a real request confirmed that claude.ai still accepts connections made with the new version (see 1.5.1 for why this is checked).
- **The portable C# version now ships the current .NET runtime (10.0.14, was 10.0.13).** It contains Microsoft's security fixes of 25 October 2026. From now on a release is only built if its portable EXE contains the latest .NET runtime Microsoft has released. The installer version uses the .NET Desktop Runtime installed on your PC instead; keep that up to date through Windows Update or [Microsoft's download page](https://dotnet.microsoft.com/download/dotnet/10.0).
- **Updated bundled libraries.** C# version: Microsoft.Data.Sqlite and System.Net.Http.WinHttpHandler 10.0.14. Python version: the build tool setuptools 84.1.0.

## 2.3.1 — 2026-10-24

### 🔒 Security / hardening

- **The Python version now ships the image library Pillow 13.0.0 (was 12.3.0).** GitHub reported nine security advisories for 12.3.0 (one critical, six high), all fixed in 13.0.0. Each was checked against what the app does, and no way was found to trigger any of them through it: they concern reading JPEG, TIFF, GIF, EPS and PDF files and one image filter, while the app only draws its own icons and opens a single image, the logo built into the app. The library is updated anyway, so the app's safety no longer rests on that analysis. The C# version does not use Pillow.

## 2.3.0 — 2026-10-19

### ✨ New features

- **The widget now tells you whether your session limit will last.** Behind "Session" above the session bar it shows "· lasts until reset", or, if your pace of the last 30 minutes would use up the limit before it resets, "· limit in 1h 20m" in orange. It needs about 10 minutes of data after the app starts or a new 5-hour window begins, and shows nothing until then. It is calculated from the values the app already fetches, so it makes no extra requests. If the widget is made too narrow for the text, the forecast is hidden rather than cut off.
- **Release notes in the tray menu.** "Release notes" opens the notes of every version at any time, with the one you are running selected. Like the update dialog, it loads them live from GitHub when you open it.
- **The update dialog now shows what changed.** Before you update, the dialog lists every version between the one you are running and the one on offer, newest first; click one (or use the arrow keys) to read its release notes. If you skipped a few updates, you see all of them, not just the latest. The text is loaded live from the GitHub releases, so it is always the current release text. It is shown as plain text: links in it cannot be clicked, the "Open GitHub" button stays the only way to the release page. If the notes cannot be loaded, the dialog still opens and says so.

### 💄 UI

- **A redesigned update dialog.** Versions on the left, the selected version's notes on the right, the installed version for reference, and one clearly marked main button ("Download & install" in the installed C# version, "Open GitHub" otherwise). The window can be resized freely.
- **The update dialog's title bar is now dark and its icon visible.** The window icon used to fade into the white Windows 10 title bar; the dialog now uses a dark title bar and an opaque version of the logo.

### 🔧 Build / developer

- **The CHANGELOG may only use emoji that Windows 10 can draw.** Every section ends up in the update dialog, and Windows 10 shows newer emoji as empty boxes. `scripts/check_changelog_emoji.py` checks this in CI and in the release workflow before anything is pushed.
- **The docs can no longer silently fall behind the code.** `scripts/check_docs.py` fails CI and the release when a module, file, asset, script, workflow or config key is not documented, and `scripts/doc_sweep.py` lists every doc line a change touches so outdated descriptions are found before they ship; for Claude Code, a project hook blocks commits until that review is done. Several outdated passages were corrected along the way (the installer's .NET runtime handling, the C#-only one-click updates, the draft-and-sign release flow).

## 2.2.5 — 2026-10-17

A maintenance release: no new features and no change in behaviour, only updated components with their security fixes.

### 🔒 Security / hardening

- **The portable C# version now ships the current .NET runtime (10.0.13).** The portable EXE carries its own copy of .NET and WPF. 2.2.4 included version 10.0.10, which is affected by 23 published Microsoft security advisories. Each was checked against what the app does, and no way was found to trigger any of them through it: the app opens no documents, XAML, XPS or font files, prints nothing, uses no XML and loads only its own built-in images. The bundled copy is updated anyway, so its safety no longer rests on that analysis. The installer version uses the .NET Desktop Runtime installed on your PC instead; keep that up to date through Windows Update or [Microsoft's download page](https://dotnet.microsoft.com/download/dotnet/10.0).
- **The Python version is now built with Python 3.14.8 (was 3.14.4).** Its upstream releases include security fixes, among others in the `ssl` and `urllib` modules, in `tarfile`/`zipfile` and in the bundled XML parser. Before the switch, a real request confirmed that claude.ai still accepts connections made with the new version. This matters because an earlier change of the build Python caused constant "Session expired" errors (see 1.5.1).
- **Updated bundled libraries.** C# version: Microsoft.Data.Sqlite and System.Net.Http.WinHttpHandler 10.0.12, SQLitePCLRaw 3.0.5. Python version: anyio 4.14.2 (contains a security fix), tzdata 2026.5, and the PyInstaller build tool 6.22.3.

## 2.2.4 — 2026-07-25

### 🔒 Security / hardening

- **The update dialog's "Open GitHub" button now only ever opens a real github.com page.** The release page address was taken from GitHub's API response and opened as-is. In the app's threat model — where even a fully compromised GitHub account must not be able to harm you — that value is untrusted, and the "open" action can do more than open a web page (a local path or `file://`/network value could launch a program). Both variants now verify the address is an `https://github.com/…` URL before opening it and otherwise fall back to the app's own fixed releases page. The cryptographically verified "Download & install" path was never affected.
- **The C# installer no longer downloads and silently runs the .NET runtime for you** when it's missing. It now opens Microsoft's official, direct runtime download in your browser so you install it yourself — which means Windows checks the installer's Microsoft signature and shows "Microsoft Corporation" as the verified publisher, instead of the setup fetching an executable and running it with admin rights unverified. The link goes straight to the correct download, so there's nothing to hunt for.

### 🐛 Bug fixes

- **Your settings file can no longer be corrupted by a crash or power cut while it is being saved.** The config is now written to a temporary file and swapped into place in a single atomic step, so an interrupted save leaves either your previous settings or the complete new ones — never a half-written `config.toml` that the app would refuse to start from.

## 2.2.3 — 2026-07-23

### 🔧 Changed

- **Network errors in the C# log now name the actual cause.** A failed poll used to log only .NET's generic "An error occurred while sending the request.", which said nothing about *why*. The log line now carries the innermost cause plus the WinHTTP error code — name not resolved, TLS/security channel, cannot connect, timeout — so a recurring problem can be told apart from a passing blip without guesswork.

## 2.2.2 — 2026-07-22

### 🔧 Changed

- **C# in-app update now runs the normal, visible installer** instead of a silent background install. When you choose "Download & install", the verified installer opens as an ordinary setup wizard (the same one you'd get by downloading it yourself) and relaunches the app when it finishes. This removes an install technique — a hidden helper silently running a freshly-downloaded file out of the temp folder — that some antivirus tools (e.g. Bitdefender) flagged as suspicious behaviour, even though the download is cryptographically verified before anything runs. The signature/hash/anti-rollback checks are unchanged; only the final launch is now indistinguishable from a normal install. The staged installer is kept under the app's own `%LOCALAPPDATA%` folder rather than `%TEMP%`, and is deleted automatically once the updated app relaunches.

## 2.2.1 — 2026-07-22

### 🔒 Security / hardening

- **Update anti-rollback is now durable across restarts (C# installer).** The updater already refused any release that wasn't strictly newer than the running version; it now also remembers the highest version this install has ever run (`update_version_floor`) and refuses anything at or below it. This closes a narrow downgrade path: even a validly-signed *older* release (e.g. served by a compromised GitHub account) can no longer be installed over a build that once ran something newer.
- **Release-integrity workflow no longer inlines the release tag into its script.** The published tag is now passed to the verification step as an environment value instead of being expanded into the PowerShell body, removing an expression-injection foothold (only exploitable by someone who could already publish releases, but eliminated regardless).

## 2.2.0 — 2026-07-22

### ✨ New features

- **Check for updates on demand.** Both variants now have a **Check for updates** entry in the tray menu (and the C# settings dialog has a button), so you no longer have to restart to look for a new version. It clearly tells you whether an update is available, you are up to date, or the check couldn't reach GitHub — and it surfaces a release even if you previously chose "Skip version".
- **C# installer: one-click, cryptographically verified updates.** The installed C# build can now download and install a newer release for you (**Download & install** in the update dialog) instead of only opening the GitHub page. Security was the priority: the app installs an update **only** if a signature made with an offline key — one that never exists on GitHub or in CI — verifies against a public key built into the app, the download's SHA-256 matches that signed manifest, and the version is strictly newer. Anything else is refused and nothing is run. The portable EXE and the Python variant keep opening the GitHub page (a single-file EXE can't safely replace itself).

### 🐛 Bug fixes

- **C# variant: the widget no longer jumps when Anthropic's peak-hour banner appears or disappears.** Its bottom edge is now anchored, so the extra banner height grows the window upward and the resting position stays put across every peak/non-peak transition — matching the Python variant (which fixed the same issue in 1.4.1). The saved position is stored as a height-invariant bottom anchor, so restarting during peak hours can no longer drift the widget.

## 2.1.1 — 2026-07-21

### 🐛 Bug fixes

- **The tray tooltip no longer shows a bogus third "Unknown (spend)" entry behind the session and weekly values.** claude.ai's usage response recently gained a `spend` object (credit-balance metadata, not a usage limit); both variants mistook every non-`extra_usage` object for a usage bucket and rendered it with the generic "Unknown (…)" label. A response object is now only treated as a bucket when it carries a real utilization value, so genuinely new limit buckets still appear while metadata like `spend` is ignored.

## 2.1.0 — 2026-07-20

The tracker now ships in **two variants** in every release — pick one on the ["Which version is for me?"](https://github.com/Liwindo/ClaudeUsageTracker#which-version-is-for-me) table. Both monitor the same claude.ai limits and read the same Firefox cookies; they share one version number from now on (which is why the Python variant jumps from 1.5.2 straight to 2.1.0).

### ✨ C# variant (new)

- First release of the C#/.NET 10 port, available two ways:
  - `ClaudeUsageTracker-Setup-2.1.0.exe` — per-user installer (no admin rights): Start-menu entry, optional autostart, uninstaller. Detects a missing .NET 10 Desktop Runtime and offers to download it from the official Microsoft link.
  - `ClaudeUsageTracker-Portable-2.1.0.exe` — everything in a single EXE, no installation, no dependencies.
- What it adds over the Python variant: a **settings dialog** (no more hand-editing config.toml), **clickable notifications** (click → claude.ai, missed ones land in the Action Center), an **instant re-poll** after standby resume or network return (offline it doesn't poll at all), efficiency mode (EcoQoS), per-monitor DPI sharpness, edge snapping, animated bars — and a smaller memory footprint.
- Runs side by side with the Python variant: own config folder (`%APPDATA%\claude-usage-tracker-cs`), own autostart entry, own process name.

### 🐍 Python variant

- No functional changes — `ClaudeUsageTracker.exe` keeps working exactly as in 1.5.2; the version only moves in lockstep with the new C# variant.

### 📦 Both

- Releases now include a `SHA256SUMS.txt` with checksums of all three EXEs.

## 1.5.2 — 2026-07-02

### 🐛 Bug fixes

- When the 5-hour session window has ended and the next one hasn't started yet, the widget footer now says "Waiting for first message" (translated into all 9 languages) instead of the garbled "reset resetting…". A new session only begins with your first message, so there is no countdown to show in that state.

## 1.5.1 — 2026-07-01

### 🐛 Bug fixes

- **The released EXE could no longer reach claude.ai (constant 403 "Session expired" even with a fresh Firefox login).** The GitHub build runner compiled the 1.5.0 EXE with its preinstalled Python 3.12, whose bundled OpenSSL produces a TLS fingerprint Cloudflare currently blocks. The build Python is now pinned to 3.14.4 (`.python-version`) — the same runtime the EXE was always built with locally, which Cloudflare accepts. Cookie reading itself was never affected.
- The widget's footer status line (e.g. "Session expired — open claude.ai in Firefox") no longer gets cut off at the right edge. Like the peak-hour banner, it now wraps to as many lines as needed for the current widget width — translations made these texts longer than the widget — and the window grows to keep every line visible, shrinking back once a shorter status arrives.

## 1.5.0 — 2026-07-01

### ✨ New features

- **The app is now multilingual.** All visible texts — widget, tray menu, desktop notifications, update dialog, and error messages — are available in English, German, French, Spanish, Italian, Portuguese, Dutch, Polish, and Russian. The language follows the Windows display language automatically; a new `language` option in `config.toml` (default `"auto"`) can pin it to a specific language. Log file entries stay English so logs remain shareable for support.

## 1.4.3 — 2026-06-24

### 💄 UI

- The "update available" dialog shown at startup is now clearly branded as Claude Usage Tracker: it leads with the app logo and name plus an "Update available" header, so it's immediately obvious which app is reporting the update rather than relying on the title bar alone. The window title was shortened so it is no longer clipped in the compact dialog.

### 🔧 Build / developer

- The local build scripts (`build_exe.bat` / `build_exe_clean.bat`) now enforce the same quality gates as the GitHub release workflow: a CHANGELOG check for the current version, byte-compilation, the full test suite, and an abort if the existing EXE is locked — so a local build can no longer silently produce a stale or untested EXE.
- Batch files are pinned to CRLF line endings (via `.gitattributes`) so `cmd.exe` parses them correctly regardless of editor or `core.autocrlf`.
- The clean build now calls `build_exe.bat` by absolute path, avoiding a transient failure when the working directory was being synced.

## 1.4.2 — 2026-06-23

### ✨ New features

- The version number in the title row now appears only on hover, just like the refresh / minimise / quit buttons — the resting widget stays clean.

### 🐛 Bug fixes

- The peak-hour warning is now fully readable at any widget size. Its text wraps to as many lines as needed and the widget grows taller to fit, instead of being clipped on the right when the widget is made narrow.

## 1.4.1 — 2026-06-20

### 🐛 Bug fixes

- The widget no longer creeps slightly downward on each restart or peak/non-peak transition. The peak-hour banner's grow/shrink now derives from an authoritative, banner-free window frame and re-asserts its position after Windows settles the resize — so a reverted move can no longer drift the bottom edge (or the saved position) down by the banner height.

## 1.4.0 — 2026-06-11

### ✨ New features

- **The running version is visible in the app** — in the widget's title row and as a header line in the tray menu.
- **Skip a release you don't want.** The update dialog now has a third button, **Skip version** — that release will never be offered again, while anything newer still triggers the dialog. (Undo by clearing `skip_update_version` in the config.)
- **Start with Windows.** Set `autostart = true` in the config and the app registers itself to launch at login (current user, packaged EXE only). The entry is kept in sync on every start, so a moved EXE re-registers itself automatically.
- **Only one instance at a time.** Launching the EXE while it's already running now just shows a short hint instead of starting a second tray icon that doubles every request to claude.ai.
- **The config file maintains itself.** `config.toml` always contains every available option. When an update introduces a new option, it is appended to your existing file with its default value on the next start — you only ever change values, never add keys.

### 🔧 Under the hood

- Releases are now built, tested, and published automatically on clean GitHub runners, with release notes sourced from this changelog
- A test suite (33 tests) guards the config migration, usage-response parsing, notification thresholds, and the update check; CI runs it on every change
- Workflow hardening: minimal token permissions, supply-chain-pinned actions (CodeQL: zero findings); Dependabot keeps the pinned actions updated
- The version number now lives in a single place (`__init__.py`)

### 📝 Docs

- README: widget screenshot, CI badge, and a 40 % trim with the same information

## 1.3.0 — 2026-06-10

### ✨ New features

- **Update check on startup** (once per start): if a newer release exists on GitHub, a dialog offers to open the release page. Disable with `update_check = false`.
- **User-Agent override** (`user_agent` in config.toml) — fix Cloudflare blocks after a Firefox update without waiting for a new build.

### 🐛 Bug fixes

- First poll result is shown immediately instead of up to 30 s of "connecting…"
- Reset notifications fire once per limit instead of once per threshold; slowly declining usage no longer triggers a false "limit has reset" toast
- Desktop notifications work in the packaged EXE (they silently failed before)
- Long tray tooltips no longer break the data display
- Lowercase `log_level` values no longer crash the app at startup
- Exponential backoff on rate limiting (HTTP 429)
- Firefox profile auto-detection honours the default profile; Firefox container cookies can no longer shadow the regular login
- The widget can no longer get stuck off-screen after a monitor change

## 1.2.0 — 2026-06-09

- Peak-hour banner with automatic conversion to your local time zone

## 1.1.0

- Premium glass widget redesign

## 1.0.0

- Initial public release
