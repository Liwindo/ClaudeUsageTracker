# Requirements

The behavioural contract both variants of Claude Usage Tracker
([`python/`](python/) and [`csharp/`](csharp/)) must satisfy. It exists because
many of these requirements are **invisible** — they are not obvious from the UI
and were each learned from a bug. When only one variant encoded such a rule (in
a code comment or a `CHANGELOG` line), re-implementing the other variant silently
lost it. The peak-hour banner shifting the widget's position (fixed in the Python
variant back in 1.4.0/1.4.1, missing from the C# port until it was reported) is
the canonical example. This file is the single, shared source of truth so that
can't happen again.

Each requirement has a stable ID (`R-<area>-<n>`). Use it in commit messages,
test names, and PR descriptions so a requirement and its proof stay linked.

## Keeping this file complete

**This is the part that matters most.** A requirement that lives only in one
variant's head will be lost again.

1. **Every behavioural change adds or updates a requirement here — in the same
   commit/PR.** New feature, bug fix that establishes an invariant, or a
   deliberate behaviour change: edit this file as part of the change, never
   afterwards.
2. **Cross-variant requirements MUST be implemented in both variants,** or
   explicitly marked `variant-specific` with the reason. A change to shared
   behaviour that touches only one variant is incomplete.
3. **Every requirement that can be tested MUST cite its test** under
   *Verified by*. If it can only be verified by running the app (GUI/OS/timing),
   say so under *Verified by* — do not leave it unproven.
4. The pull-request template ([`.github/pull_request_template.md`](.github/pull_request_template.md))
   carries this as a checklist item; CI and review should treat an un-updated
   `REQUIREMENTS.md` on a behavioural change as a defect.
5. Keywords **MUST / MUST NOT / SHOULD** are used in the RFC 2119 sense.

---

## 1. Cross-variant parity & versioning

- **R-parity-1** — The two variants MUST present the same usage information and
  read the same claude.ai session (the user's Firefox cookies). Anything a user
  can observe about *what* is reported MUST match; *how* it is rendered may
  differ (the C# variant has a settings dialog, clickable toasts, animations).
- **R-parity-2** — The variants share one version number and ship in lockstep:
  one tag `vX.Y.Z` builds all release assets. Neither variant's version moves
  without the other's. *Origin: 2.1.0 (monorepo).*
- **R-parity-3** — The two variants MUST run side by side without interfering:
  separate config directories (`%APPDATA%\claude-usage-monitor` vs.
  `claude-usage-tracker-cs`), separate autostart entries, and separate
  single-instance mutexes. *Verified by: distinct constants in `AppPaths`,
  `Autostart`, `Program` (C#) / `config.py`, `autostart.py`, `__main__.py` (Py).*
- **R-parity-4** — Translations have a single source: the Python locale catalogs.
  The C# catalogs are generated (`scripts/export_locales.py`) and CI fails on
  drift. C#-only strings (settings dialog, toast hints) are the only strings
  maintained directly in the JSONs, and MUST exist in all nine languages.

## 2. Data source — Firefox cookies

- **R-cookie-1** — Cookies MUST be read **read-only** from Firefox's
  `cookies.sqlite` (SQLite read-only open), never copied and never written.
  *Verified by: `SqliteOpenMode.ReadOnly` (C#) / `mode=ro` URI (Py).*
- **R-cookie-2** — Default-container cookies MUST win over per-container cookies
  for the same name, so a container login can't shadow the real session.
  *Verified by: `FirefoxCookies` container sort (C#) / cookie merge (Py).*
- **R-cookie-3** — Profile selection MUST honour `profiles.ini`: an
  `[Install…]` default first, then a `[Profile*]` with `Default=1`, then any
  existing profile.
- **R-cookie-4** — Reading cookies MUST NOT require Firefox to be closed
  (WAL journal mode allows concurrent read-only access).

## 3. Networking & resilience

- **R-net-1** — The app talks only to: `claude.ai` (usage data),
  `api.github.com` / `github.com` (update check, release notes, opening the release page), and
  — only when the user starts an in-app update (§13) — the GitHub release asset
  hosts `github.com` / `*.githubusercontent.com` to download the signed manifest
  and installer. No other outbound requests. See also §10. *Origin: Privacy section.*
- **R-net-2** — claude.ai endpoints and response schemas are **reverse-engineered
  and undocumented**; code touching them MUST stay marked `REVERSE-ENGINEERED`
  and MUST degrade gracefully (no crash) when the schema changes.
- **R-net-3** — On HTTP 429 the poller MUST back off exponentially (double the
  effective interval per consecutive 429, capped; reset to normal on success).
  *Verified by: `PollerTests` / `NextBackoffFactor` (C#) / poller backoff tests (Py).*
- **R-net-4** — A `user_agent` config override MUST let a user fix a Cloudflare
  block after a Firefox update without a rebuild. *Origin: 1.3.0.*
- **R-net-5** — *variant-specific (build):* The **Python** release EXE MUST be
  built with the pinned Python (`.python-version`), whose OpenSSL TLS
  fingerprint Cloudflare accepts; the runner's default Python is blocked. The
  **C#** variant MUST use the WinHTTP handler at runtime for the same reason
  (the .NET sockets handler's fingerprint gets a Cloudflare 403). *Origin: 1.5.1.*
- **R-net-6** — The first poll result MUST be shown as soon as it arrives, not
  after a fixed delay (no lingering "connecting…"). *Origin: 1.3.0.*
- **R-net-7** — The release-page URL opened from the update dialog ("Open
  GitHub") comes from the API response's `html_url`, which is **untrusted** under
  the compromised-GitHub model (§13). Before it reaches the OS "open" sink
  (`ShellExecute` / `os.startfile` via `webbrowser.open`) it MUST be validated as
  an **HTTPS URL whose host is exactly `github.com`**; anything else — another
  host, a non-HTTPS scheme, or a `file://`/UNC value that the sink would launch
  as a *program* — MUST be dropped in favour of the app's own constant releases
  URL. *Verified by: `IsAllowedReleaseUrlAcceptsOnlyHttpsGitHubCom` /
  `EvaluateFallsBackToCanonicalUrlForHostileReleaseUrl` (C#),
  `test_is_allowed_release_url` / `test_hostile_html_url_falls_back_to_releases_page`
  (Py).*
- **R-net-8** — Release-note bodies (R-life-6) are **untrusted** under the same
  compromised-GitHub model. They MUST reach the UI only as plain text with at
  most a bold flag: never rendered as HTML or rich markup, links reduced to their
  text and **not clickable**, control and format characters removed (BOM, bidi
  overrides, zero-width spaces; only the emoji joiner ZWJ is kept), line endings
  normalised, and the amount capped (10 versions, 150 blocks, 1500 code points
  per block). The parser MUST behave identically in both variants: both suites run
  the shared cases in `python/tests/fixtures/release_notes_cases.json`, including
  the parse of the real GitHub releases. *Verified by: `test_release_notes.py`
  (Py) / `ReleaseNotesTests` (C#).*

## 4. Usage-response parsing

- **R-parse-1** — A response object is a real usage bucket **iff it carries a
  non-null `utilization`**. Sibling metadata objects (`extra_usage`, `spend`, …)
  MUST be ignored so they never surface as a bogus "Unknown (…)" bucket.
  *Origin: 2.1.1. Verified by: `test_from_api_response_skips_metadata_objects_*`
  (Py) / `FromApiResponseSkipsMetadataObjectsWithoutUtilization` (C#).*
- **R-parse-2** — Unknown *bucket* keys (a new codename with a real utilization)
  MUST still be shown with a generic "Unknown (…)" label rather than dropped, so
  a new Anthropic limit never silently disappears.
- **R-parse-3** — The 5-hour session bucket is `five_hour`; the weekly value is
  the highest non-session bucket. Bucket display order is stable (session first,
  then weekly buckets); unknown buckets sort last by ordinal key.
- **R-parse-4** — `utilization` MUST be parsed both as a plain number (current
  API) and from the older `{parsedValue|source}` object form. *Origin: pre-2026-05.*

## 5. Widget geometry & rendering

- **R-widget-1** — The widget's **bottom edge is anchored**. When runtime content
  changes its height — the peak-hour banner appearing/disappearing, or footer
  status text wrapping — the bottom edge MUST stay put and the top MUST move; the
  window MUST NOT grow downward. A peak/non-peak transition MUST NOT shift the
  widget's resting position. *Origin: 1.4.1 (Py) / this file (C# port gap).
  Verified by: `WidgetGeometryTests` + real-window harness (C#) / widget refit
  logic (Py).*
- **R-widget-2** — The saved position MUST be **height-invariant** (persist the
  bottom-edge anchor, not the live top), so restarting while the peak banner is
  showing cannot drift the widget. Legacy top-only saved files MUST migrate to a
  bottom anchor on first layout. *Verified by: `WidgetGeometryTests` (C#).*
- **R-widget-3** — Long text (footer status line, peak banner) MUST wrap to as
  many lines as needed for the current width and the window MUST grow to keep
  every line visible, shrinking back when the text gets shorter — never clipped
  at the right edge. *Origin: 1.2.0 / 1.4.2 / 1.5.1.*
- **R-widget-4** — A saved position on a monitor that no longer exists MUST be
  clamped back into the virtual desktop so the widget is never unreachable.
  *Origin: 1.3.0. Verified by: `WidgetGeometry.ClampBottom` test (C#) /
  clamp on restore (Py).*
- **R-widget-5** — When the 5-hour window has ended and the next hasn't begun,
  the footer MUST read "waiting for first message" (localized), not a countdown
  — a new session starts only with the first message. *Origin: 1.5.2.* While the
  weekly limit for all models (`seven_day`) is at 100 %, the footer MUST instead
  read "Weekly limit reached · reset <countdown>" with the time to the weekly
  reset (days + hours from 24 h on) and its dot follows that reset: no message
  is accepted then, so neither the session countdown nor "waiting for first
  message" applies. A model-specific weekly bucket at 100 % does not count.
  *Verified by: `test_week_used_up_footer*` (Py) / `WeekUsedUpFooter*` (C#).*
- **R-widget-6** — The peak-hour banner MUST show only inside Anthropic's peak
  window (weekdays 05:00–11:00 Pacific Time), converted to the OS's local zone.
  *Origin: 1.2.0. Verified by: `PeakHourWindowLocal` tests.*
- **R-widget-7** — The running version MUST be visible in the app (widget title
  row and tray menu). *Origin: 1.4.0.*
- **R-widget-8** — The session label above the session bar MUST carry a
  forecast: `" · limit in <countdown>"` (warning colour) when the pace of the last
  30 min would reach 100 % before `resets_at`, otherwise `" · lasts until reset"`
  (localized). The pace is the rise between the oldest and the newest sample of
  that window and needs at least 10 min of samples; until then, at 100 %, once
  the window has ended, after a poll error, and while the weekly limit for all
  models is at 100 % (the session value is frozen then) nothing is shown.
  Samples of an earlier window MUST NOT count: a `resets_at` that moves by more
  than 10 min (or a clock that goes back) starts over. It uses only the data
  every poll already fetches — no extra request. The forecast is shown in full or not at all,
  never clipped and never pushing the percent aside; at the default width it
  fits in every language. The samples MUST survive an app or PC restart: they
  are written after every poll to `forecast.json` in the app's data folder
  (atomically, times and percentages only, same format in both variants) and
  restored on start only while the newest sample is at most 30 min old (older
  ones could never count) and not more than 60 s in the future, and the stored
  window is not over. On the first live poll a moved `resets_at` or a lower
  percent than the stored one (usage never falls within a window: another
  account, or the limits were reset) drops them. A missing or unreadable file
  just means measuring anew. *Verified by: `forecast_cases.json` (`cases`,
  `restore_cases`) run by `test_forecast.py` / `SessionForecastTests`; file
  round-trip tests there; `test_widget_forecast.py` / `WidgetForecastTests` (all
  languages fit, too narrow hides, error clears); real run with live polls.*
- **R-widget-9** — The weekly label above the weekly bar MUST carry a forecast
  in the same form as R-widget-8 (`" · limit in <countdown>"` in the warning
  colour, or `" · lasts until reset"`), for the bucket the weekly bar shows. The
  pace is the average since the weekly window started — `seven_day_breakdown.window_started_at`
  for the all-models week (REVERSE-ENGINEERED), otherwise 7 days before the
  bucket's `resets_at` (the weekly reset is a fixed time each week) —
  extrapolated to the reset. It needs a full day of the week (so a night is in
  the average); before that, at 100 %, once the week is over, and after a poll
  error nothing is shown. It needs only the current poll, so it is there right
  after every start. Shown in full or not at all; at the default width it fits
  in every language. *Verified by: `forecast_cases.json` (`week_cases`) run by
  `test_forecast.py` / `SessionForecastTests`; `test_widget_forecast.py` /
  `WidgetForecastTests` (weekly fit, waits a day, error clears).*

## 6. Tray icon & tooltip

- **R-tray-1** — The tray tooltip MUST be clipped to the platform limit
  (`NOTIFYICONDATAW.szTip` = 127 usable chars) so a long tooltip can never make a
  poll cycle fail. *Origin: 1.3.0. Verified by: `ClipTip` test (C#) /
  `_clip_tip` (Py).*
- **R-tray-2** — The tray icon MUST show both limits of the most recent poll: an
  outer ring for the weekly value and an inner disc for the session value,
  separated by a transparent gap (proportions of a 16 px icon: 2 px ring, 1 px
  gap). Ring and disc use the same value and colour as the widget's weekly and
  session bars: green below 40 %, yellow from 40 %, orange from 75 %, red from
  90 % (orange and red where claude.ai's own usage meter warns). The ring is a
  progress ring: the weekly percent (clamped to 0–100) of it, clockwise from
  12 o'clock, is drawn in that colour, the rest in a track grey (`#4b5563`,
  darker than the no-data grey), so the ring also shows roughly how much of
  the week is left. While the weekly limit for all models (`seven_day`) is at
  100 % the disc MUST be red as well — no session can be used then. With only
  one of the two values the icon is a plain circle in that value's colour; no
  data or a poll error = grey. The tooltip lists every bucket. *Replaces the
  earlier session-only colour. Verified by: `tray_icon_cases.json` (colours
  and `fill`) run by `test_tray.py` / `TrayIconTests`; icon pixel tests there
  (ring, gap, disc, fill at 0/25/50/100 %); real run in the tray at 125 %
  scaling (side-by-side test builds, 2026-12-27).*

## 7. Notifications

- **R-notify-1** — A threshold toast fires **once per limit per crossing**, not
  once per threshold, and MUST NOT re-fire while usage stays above the threshold.
  *Origin: 1.3.0. Verified by: `NotificationManagerTests` (C#) / notify tests (Py).*
- **R-notify-2** — A "limit has reset" toast fires **once per bucket** on a real
  reset. A slow decline in usage MUST NOT be mistaken for a reset. *Verified by:
  `NotificationManagerTests.ResetToastFiresOncePerBucket` / `SlowDeclineRearmsSilently`.*
- **R-notify-3** — Hysteresis MUST prevent oscillation around a threshold from
  producing repeat toasts. *Verified by: `HysteresisBlocksOscillation`.*
- **R-notify-4** — Desktop notifications MUST work in the packaged build (not
  only when run from source). *Origin: 1.3.0.*

## 8. Configuration

- **R-config-1** — Config is TOML at the variant's config dir (see R-parity-3).
  `%APPDATA%` MUST be resolved via the environment variable, never via the home
  directory (group-policy redirection).
- **R-config-2** — The config file is self-maintaining: on load, keys missing
  from the file MUST be written back with their defaults, so a user never has to
  add keys by hand after an update. *Origin: 1.4.0.*
- **R-config-3** — `poll_interval_seconds` MUST be floored at 10 s; anything
  lower would busy-loop against claude.ai. *Verified by: `Config` load (C#) /
  `Config.load` (Py).*
- **R-config-4** — Every variant MUST support at least: `language`,
  `poll_interval_seconds`, `update_check`, `skip_update_version`, `user_agent`,
  `autostart`, `log_level`. A lowercase `log_level` MUST NOT crash startup.
  *Origin: 1.3.0 / 1.4.0 / 1.5.0.*
- **R-config-5** — Log entries MUST stay English regardless of UI language so
  logs remain shareable for support. *Origin: 1.5.0.*
- **R-config-6** — The config file MUST be written **atomically**: serialise to a
  sibling temp file, then rename it into place (an atomic same-volume move). A
  crash or power-loss mid-write must never leave a truncated `config.toml` that
  fails to parse and blocks the next start. *Verified by:
  `SaveIsAtomicAndLeavesNoTempFile` (C#) /
  `test_save_is_atomic_and_leaves_no_temp_file` (Py).*

## 9. Application lifecycle

- **R-life-1** — Launching a second instance MUST NOT start a second tray icon;
  it MUST detect the running instance (named mutex) and exit with a hint. Doubling
  the instances would double every request to claude.ai. *Origin: 1.4.0.*
- **R-life-2** — The autostart (HKCU Run) entry MUST be kept in sync with the
  `autostart` config value on every start (a moved EXE re-registers itself).
  Only the packaged build registers itself. *Origin: 1.4.0.*
- **R-life-3** — The update check runs **once per app start only** (never
  periodic — explicit owner decision). If a newer GitHub release exists it shows
  what changed (R-life-6, R-life-7) and offers Open / Skip / Cancel (plus
  Download & install in the C# installer build, §13); "Skip version" persists to
  `skip_update_version` and a
  release newer than the skipped one shows the dialog again. *Origin: 1.3.0 / 1.4.0.*
- **R-life-4** — The update checker compares against the latest GitHub release
  tag; a tag higher than the running version shows every user an update dialog,
  so a tag MUST never be pushed without bumping the version first.
- **R-life-5** — Both variants MUST offer an **on-demand "Check for updates"**
  action in the tray menu, independent of the once-per-start check and of the
  `update_check` config value. A manual check MUST distinguish three outcomes:
  a newer release (show the update dialog), up-to-date, and check-failed — a
  network error MUST NOT be reported as "up to date". It MUST ignore
  `skip_update_version` so a previously-skipped release still surfaces on an
  explicit check. *Origin: this file. Verified by: `UpdateCheckTests.Evaluate*`
  (C#) / `test_update_check.py` `evaluate_release` / `check_detailed` tests (Py).*
- **R-life-6** — The update dialog MUST show **what changed** between the running
  version and the offered one: the release notes of every published release
  (no drafts, no pre-releases) newer than the running version and not newer than
  the latest, grouped by version, newest first, at most 10 versions plus a "see
  GitHub" line for the rest. The source MUST always be the **live GitHub release
  bodies** (`GET /releases?per_page=30` on `api.github.com`), never text bundled
  into the app, so an edited release text on GitHub is what users see. The request
  is made only when an update is available, on the update-check thread before the
  dialog opens, for the startup and the manual check alike (and on request from
  the tray menu, R-life-8). The notes are
  best-effort: if they cannot be loaded, the dialog MUST still open and say so,
  and the update decision itself MUST NOT depend on them. The box grows with its
  content up to a fixed height and then scrolls. *Verified by:
  `test_release_notes.py` (selection + `check_detailed` with notes / failing
  notes / no request when up to date) and `ReleaseNotesTests` (C#); dialog: real
  app runs with a lowered version, screenshots of both variants (GUI).*
- **R-life-7** — The update dialog MUST look and behave the same in both
  variants (`update_dialog.py` / `UpdateDialog.cs`, shared colour values): a
  left column with logo, app name, "Update available", the version jump
  (running → latest), the offered versions newest first (click or Up/Down
  selects, the selected one is highlighted) and the installed version below
  them; the right side shows the selected version's notes with a "latest" chip
  on the newest. If the list was truncated it ends with the "see GitHub" hint;
  if the notes are unavailable there is no list, only the hint. "Skip version"
  appears only where skipping is offered. The primary (green) button is "Open
  GitHub", or "Download & install" in the C# installer build, whose progress is a
  text line only (the installer knows its step, not a percentage). The title bar
  MUST be dark (DWM immersive dark mode, ignored where unsupported) and its icon
  MUST be the opaque tile logo (`logo_tile.*`): `logo.png` is translucent and
  vanishes on a light caption. The window is resizable with a minimum size that
  always fits the version list; its size is never stored. Only the corners
  differ: tkinter draws them square. *Verified by: `test_update_dialog.py` (Py) /
  `UpdateDialogTests` (C#); looks: screenshots of the real apps against the
  design canvas (GUI).*
- **R-life-8** — Both variants MUST offer **"Release notes"** in the tray menu. It
  opens the update dialog read-only at any time: every published release (same
  rules and caps as R-life-6, without the version window), newest first, the
  installed version selected and marked "installed" (the newest if it is not
  among them), the newest marked "latest". It has no update actions: no version
  jump, no Skip, no install, only "Close" and "Open GitHub", which opens the
  app's fixed releases page. The notes are fetched live (`GET
  /releases?per_page=30`) off the UI thread, only when the user chooses the entry,
  independent of `update_check`; if they cannot be loaded the dialog says so.
  Only one dialog at a time: an open update dialog is raised instead. *Verified
  by: shared `history` cases in `release_notes_cases.json` (`test_release_notes.py`
  / `ReleaseNotesTests`); `test_update_dialog.py` history tests /
  `ReleaseNotesViewTests` (C#); real runs with live GitHub notes, screenshots of
  both variants (GUI).*

## 10. Privacy & security

- **R-priv-1** — No telemetry, analytics, or outbound request beyond the two
  hosts in R-net-1. The README Privacy section MUST list every outbound request
  and MUST be updated whenever a new one is added.
- **R-priv-2** — Cookies are read locally and sent only to claude.ai over HTTPS;
  they MUST NOT be persisted by the app or sent anywhere else (see R-cookie-1).
- **R-priv-3** — The app is not affiliated with Anthropic and MUST say so where
  it identifies itself.

## 11. Localization

- **R-i18n-1** — All user-visible text (widget, tray menu, notifications, dialogs,
  errors) MUST be available in the nine supported languages
  (en, de, fr, es, it, pt, nl, pl, ru). *Origin: 1.5.0.*
- **R-i18n-2** — Language follows the Windows display language by default; a
  `language` config value pins it. Placeholder/key parity across catalogs MUST
  be enforced by a test. *See R-parity-4.*

## 12. Build & release

- **R-rel-1** — Each variant has a single version source (Python `__init__.py`
  `__version__`; C# csproj `<Version>`). `scripts/bump_version.ps1 X.Y.Z` sets
  both. *Origin: 1.4.0 / 2.1.0.*
- **R-rel-2** — A release requires a matching `CHANGELOG.md` section; the release
  workflow **hard-fails** without one. This guard MUST NOT be removed.
- **R-rel-3** — A version-consistency guard MUST fail the release if the tag, the
  Python version, and the C# version disagree.
- **R-rel-4** — A release MUST publish all four assets (`ClaudeUsageTracker.exe`,
  `ClaudeUsageTracker-Setup-X.Y.Z.exe`, `ClaudeUsageTracker-Portable-X.Y.Z.exe`,
  `SHA256SUMS.txt`); the workflow MUST hard-check the C# Setup EXE exists (the
  build only warns if Inno Setup is missing).
- **R-rel-5** — Local and CI builds MUST run the same quality gates
  (changelog check, byte-compile/build, full test suite) so a build can't ship
  stale or untested code. *Origin: 1.4.3.*
- **R-rel-6** — `CHANGELOG.md` MUST only use emoji that Windows 10 can draw,
  because every section becomes a release body shown in the update dialog
  (R-life-6), and Windows 10's emoji font draws Emoji 13+ and joined sequences
  (ZWJ, skin tones, flags, keycaps) as boxes or loose parts.
  `scripts/check_changelog_emoji.py` enforces an allowlist that was checked by
  screenshot in both toolkits. It runs in CI and in the release workflow **before
  anything is pushed**. *Verified by: `test_changelog_emoji.py`.*
- **R-rel-7** — The tracked docs MUST name everything that exists: every Python
  module, C# source/data file and asset in its variant's README, every script
  and workflow in a tracked doc, every Python config key in python/README.md.
  `scripts/check_docs.py` enforces this in both CI workflows and in the release
  workflow before anything is pushed; CLAUDE.md is gitignored and never counts.
  Prose about changed behaviour cannot be checked mechanically, so every change
  MUST be reviewed with `scripts/doc_sweep.py`, which lists each doc line (with
  context) that mentions what the change touched; the PR checklist requires it.
  The project website `docs/index.html` (GitHub Pages) repeats README facts
  (features, download sizes, privacy, FAQ), so it is a tracked doc too and the
  sweep lists its lines.
  For Claude Code sessions a local hook (`.claude/settings.json`, not tracked;
  its entry is in the docstring of `scripts/doc_commit_guard.py`) denies
  `git commit` while check_docs fails or until `doc_sweep.py --ack` recorded a
  review of exactly the current changes.
  *Origin: docs fell behind three times in a row because they were updated
  from memory and file lists, not swept. Verified by: `test_docs_checks.py`
  (incl. `test_website_is_a_tracked_doc`);
  hook: pipe-tests of all four cases and a live blocked commit (2026-10-19).*
- **R-rel-8** — *variant-specific (C# portable build):* The portable EXE carries
  its own .NET runtime, which nothing updates on the user's PC. The release
  workflow MUST fail before the draft is created unless both runtimes in it
  (`Microsoft.NETCore.App`, `Microsoft.WindowsDesktop.App`) are the latest
  runtime of their channel in Microsoft's release metadata
  (`scripts/check_bundled_runtime.py`, fails closed when the metadata is
  unreachable). *Origin: 2.2.4 shipped 10.0.10 while 10.0.13 was current, and
  .NET 10.0.14 was released right before 2.3.2. Verified by:
  `test_bundled_runtime.py`; the script fails on the real 2.3.1 portable EXE
  (10.0.13 vs. 10.0.14).*

## 13. In-app update download & install

*variant-specific (C# installer build).* The **portable** C# EXE and the
**Python** variant MUST NOT self-update; they keep the "open GitHub" path
(self-replacing an arbitrarily-located single-file EXE is unsafe). Auto-install
is gated to the installed build (`INSTALLER_UPDATER`). The overriding goal:
**a compromised GitHub account, repository, or CI MUST NOT be able to make the
app install an attacker's build.**

- **R-update-1** — The installer build MAY offer, from the update dialog, to
  download and install a newer release. It MUST do so only after the user
  explicitly starts it (no silent/background auto-update). *Verified by: real
  install run (GUI/OS) — see CHANGELOG 2.2.0; `UpdateVerifierTests`.*
- **R-update-2** — An update MUST be installed only if a detached signature over
  the exact `update.json` manifest bytes verifies against a **public key embedded
  in the app** (`UpdateKeys.json`), using an **offline** private key that never
  exists in the repo or CI. A tampered manifest or a signature from any other key
  MUST be refused. This is the anchor that a checksum file cannot provide (whoever
  can replace the installer can replace its checksum). *Verified by:
  `UpdateVerifierTests` (tamper/untrusted-key/malformed) + `UpdateTool` roundtrip.*
- **R-update-3** — The downloaded installer's bytes MUST match the SHA-256 and
  size recorded in the **signed** manifest (constant-time compare) before it is
  executed. *Verified by: `UpdateVerifierTests.DownloadedBytesMustMatchSignedDigest`.*
- **R-update-4** — **Anti-rollback:** the manifest version MUST be strictly newer
  than the anti-rollback floor; an equal or older version MUST be refused even if
  validly signed. The floor MUST be the greater of the running version and a
  **persisted highest-seen version** (`update_version_floor` in config), raised on
  every start and never lowered — so a later, legitimately-signed but *older*
  release cannot be pushed onto an install that has already run a newer version.
  *Verified by: `UpdateVerifierTests.EqualOrOlderVersionIsRejected`,
  `UpdateVerifierTests.SignedButOlderThanFloorIsRejected`,
  `UpdateVerifierTests.HigherVersionPicksTheGreater`; floor persistence in
  `AppOrchestrator.RaiseVersionFloor` + `ConfigTests`.*
- **R-update-5** — Assets MUST be downloaded only over HTTPS from
  `github.com` / `*.githubusercontent.com`; every redirect hop MUST be
  re-validated against that allow-list, downloads MUST be size-capped and
  time-limited, and the verified installer MUST land in a fresh per-user
  directory **under `%LOCALAPPDATA%` (never `%TEMP%`)** and be executed by that
  exact path (no TOCTOU window). The staged installer MUST be cleaned up
  automatically (on the next app start — i.e. once the updated version relaunches
  — and before staging a new one) so downloaded installers never accumulate.
  *Verified by: `UpdateVerifierTests.OnlyGithubHttpsAssetUrlsAreAllowed`; download
  hardening + `AppPaths.UpdatesDir` staging + `UpdateInstaller.CleanUpStagedInstallers`
  (called from `AppOrchestrator.Run`).*
- **R-update-6** — **Fail closed.** Any failure (no embedded key, bad signature,
  hash mismatch, disallowed host, missing asset, network error) MUST abort the
  install and leave the running app untouched; with no embedded key the feature
  is inert and no update is ever accepted. *Verified by:
  `UpdateVerifierTests.NoEmbeddedKeyFailsClosed` and the malformed-input tests.*
- **R-update-7** — **Signing can never be forgotten.** CI does the whole release
  — bump, CHANGELOG stamp, commit, tag, test, build — and publishes it as a
  **draft**; the update check follows `releases/latest`, which ignores drafts, so
  no client can see a release without a signed manifest. Exactly one step runs on
  the maintainer's machine, because it is the one step that must never be
  automatable by CI: `scripts/publish_release.ps1`, which signs `update.json`
  with the **offline** key, self-verifies against the embedded public key, uploads
  `update.json(.sig)` and only then flips the draft to published. The signing key
  is never placed in CI (an owner decision: a compromised CI must not be able to
  sign) — which is also why the draft→published flip stays local: it is what makes
  a release visible to `releases/latest`, so it must not happen before a valid
  signature exists. A CI **release-integrity** guard independently re-verifies each
  published release with the app's own verifier and fails if it is unsigned/invalid.
  *Verified by: `release.yml` (workflow_dispatch build → draft),
  `publish_release.ps1` self-verify, `.github/workflows/release-integrity.yml`.*
- **R-update-8** — Multiple embedded public keys MUST be supported so a key can be
  rotated (ship a build trusting old+new before signing with the new key).
  *Verified by: `UpdateVerifierTests.SignatureVerifiesUnderAnyEmbeddedKey`.*
- **R-update-9** — **No malware-shaped install technique.** The install step MUST
  NOT do anything a security product's behaviour engine scores as dropper-like — a
  false positive would damage the project's reputation more than the feature helps.
  Concretely it MUST NOT: spawn a hidden/`-WindowStyle Hidden` script interpreter
  (powershell/cmd) to carry out the install; run the downloaded installer with
  silent/unattended switches (`/VERYSILENT`, `/SILENT`, `/SUPPRESSMSGBOXES`, …);
  or execute a freshly-downloaded binary out of `%TEMP%`. It MUST launch the
  installer as an ordinary, **visible** ShellExecute of the staged file with **no
  arguments** (a normal Inno Setup wizard), letting the installer close/relaunch
  the app itself, then the app quits so its EXE unlocks. The lasting fix for AV/
  SmartScreen trust is Authenticode code-signing; until a certificate exists, the
  above keeps the behaviour indistinguishable from a user running the installer by
  hand. *Verified by: real install run on a machine with active AV (GUI/OS — see
  CHANGELOG); `UpdateInstaller.LaunchInstaller` (no shell, no flags, visible) +
  the codebase carrying no hidden-shell/silent-exec pattern.*
- **R-update-10** — *variant-specific (C# installer).* The setup MUST NOT download
  the .NET Desktop Runtime and execute it elevated itself (fetching an EXE and
  running it with admin rights without verifying its signature is the same weak
  link R-update-2 removes for app updates). When the runtime is missing it MUST
  instead open Microsoft's **official, direct** runtime download in the user's
  browser (a stable `aka.ms` alias that lands on the correct signed installer, so
  the user never hunts on the overview page) and let the **user** run it — Windows
  then enforces the Authenticode signature and shows Microsoft as the verified
  publisher on the UAC prompt. The app installs regardless and starts once the
  runtime is present. *Verified by: `ClaudeUsageTracker.iss` (no
  download-and-Exec; `PromptInstallRuntime` opens the signed download) — ISCC
  compiles the script incl. all nine message catalogs; the browser-open prompt is
  a real install-time path (see CHANGELOG).*
