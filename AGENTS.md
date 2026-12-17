# Windows Time Widget

## Goals and decisions

- Small, attractive, offline multi-place clock; configurable formats, fonts,
  layouts, and appearance; refresh every second. Preserve user preferences,
  last move/resize, compact fonts, rounded/glass chrome, resizing, and no taskbar
  button. Architecture/goal changes require explicit approval.
- C# + direct Win32/GDI; zero third-party packages/runtime dependencies. No
  WPF, WinForms, WebView/browser, services, or replacement framework. Microsoft
  SDK/runtime/trimming/AOT packs are legitimate build prerequisites.
- Prefer self-contained Native AOT; preserve trimming/AOT compatibility.
  Current delivery is a trimmed, compressed, self-contained managed single EXE:
  local AOT linking failed because Visual Studio's C++ linker was missing.
  Neither distribution requires end-user .NET installation. An AOT flag or
  managed build success does not prove native linking/execution.
- User chose C# and rejected Zig; do not install Zig/substitute toolchains as a
  workaround. `https://widgetcanvas.net/SKILL.md` could not support dynamic
  configuration; the approved standalone window is not a Widget Canvas
  extension or Windows Widgets Board widget.
- Optimize footprint, memory, idle CPU. No busy loops, polling threads,
  high-resolution timers, network zone lookups, or per-tick disk writes.
  Once-per-second display updates require some CPU; never promise zero usage.
- Canonical managed binary: `publish-compact\WindowsTimeWidget.exe`, not older
  `publish` outputs. Historical size ~11.3 MB is a build-specific reference,
  not a guarantee/budget.
- Exactly five themes: Glass, Midnight, Ocean, Forest, Light; coordinated
  background/clock/place/date/time-zone/heading/divider colors. Only Glass uses
  acrylic; others are solid. Settings controls remain system-colored.
  No extra themes/theme engine without a request.

## Source map

`Program.cs`: entry/message loops, rendering, timer, fonts/layout, settings,
placement/chrome. `Native.cs`: Win32/GDI/DWM interop/types/constants.
`Settings.cs`: model/defaults/validation/atomic source-generated JSON.
`WidgetTheme.cs`: palettes. `SelfTest.cs`: dependency-free checks.
`WindowsTimeWidget.csproj`: `net10.0-windows`, `win-x64`, publish/AOT flags.
`app.manifest`: as-invoker, PerMonitorV2. `README.md`: usage/resources/build/checks.

## Implementation contracts

- UI blocks in `GetMessageW`; one `WM_TIMER` rearms at the next wall-clock
  second, avoiding drift. Stop when minimized/suspended; refresh on resume/time
  changes. Reuse this mechanism, not extra timers/tasks.
- Convert a shared UTC instant with Windows `TimeZoneInfo`; use
  `zone.GetUtcOffset(utc)`, not ambiguous converted local time (DST repeated
  hours). Preserve fractional offsets and local date rollover.
- Format only visible rows/cards, preferably using stack buffers. Cache GDI
  horizontal measurements until settings/fonts/DPI/date change; avoid per-tick
  measurements, enumeration, serialization, or unnecessary resource creation.
  Restore selected GDI objects; release owned DCs/bitmaps/brushes/fonts, never
  system-owned brushes.
- List all installed Windows zones by Windows ID/display name, not curated
  cities or IANA/network data. Cities are labels; duplicate zones are allowed.
  Preserve search, add/remove/rename/reorder, custom formats, topmost, separate
  font sizes (time 10-72, place 8-48, details 8-32 DPI-scaled pixels), both
  orientations, and five themes.
- Persist only to `%LOCALAPPDATA%\WindowsTimeWidget\settings.json`, using a
  temporary file + overwrite move and source-generated JSON. New properties
  need legacy-compatible defaults. Report invalid settings explicitly;
  preserve unreadable files until explicit Save. Draft edits: Save validates/
  persists; Cancel changes nothing. Preserve unrelated fields.
- Save placement at `WM_EXITSIZEMOVE` and normal exit, not every mouse movement.
  X/Y: physical coordinates, including negative monitors; width/height:
  `double` DIP. Restore with actual window DPI, exact fractional-DPI round
  trips, and monitor work-area clamping.
- Horizontal cards: actual GDI measurements + compact padding, not fixed-width
  heuristics. Ellipsize long text; scroll on each layout's primary axis.
  Minimum width 240 DIP even for one horizontal place. Orientation changes fit
  layout; appearance changes preserve resized dimensions. Extra trailing space
  in a manually wide window must not become large inter-card gaps.
- Keep `WS_EX_TOOLWINDOW`, custom resize hit testing, `WM_NCCALCSIZE`,
  `WM_NCPAINT`, `WM_NCACTIVATE`, DWM border suppression, `SWP_FRAMECHANGED`:
  these prevent the white non-client resize frame. Unsupported glass falls
  back to solid; respect Windows transparency/accessibility preferences.
- Settings labels/topmost checkbox use matching system background/text colors
  (no grey rectangles). Rebuild fonts/layout before final `UpdateWindow` when
  applying settings to prevent stale repaint.

## Change and validation workflow

Read this file, README, affected source. Make surgical changes using existing
helpers/native controls; trace model/defaults/validation/JSON -> draft controls
-> apply/repaint/layout/DPI -> restart; update related README. Use explicit
types/static interop/source generation, not dynamic code/reflection-only
discovery. Add focused `SelfTest.cs` cases, not a test framework/dependencies.

Publish/run the changed EXE; UI changes need native-window inspection, not
serialization/build success alone. Check relevant Save/Cancel/restart,
fractional DPI, small/large fonts, both layouts/scrolling, small resizing,
theme colors, white frame/taskbar absence. Glass requires backdrop-state and
appearance checks (composited pixels need not equal palette RGB). Runtime-cost
changes need comparable artifact-size/memory/bounded-idle-CPU/native-handle
measurements; report observations, not guarantees.

Preserve/restore personal settings and exact placement around UI tests.
Capture only verified app windows; confirm ownership/path before normal
`WM_CLOSE`, never kill by name. Respect single instance. Locked publish output:
close the verified app normally or stage elsewhere; never affect unrelated
apps. Launch canonical updated output only when requested; confirm startup.
Do not add startup registration/installers.

`--self-test` does not write settings or verify UI; covers formats/validation,
all installed zones, fractional offsets, DST/dates, legacy settings, fonts,
layouts, fractional-DPI dimensions, five-theme serialization. Historical 144
zones is not a portable fixed count. No `--self-test-ui` exists.

Native test pitfalls: use PerMonitorV2-aware physical-coordinate inspection;
`FindWindowW` needs exact class/title:
`WindowsTimeWidget.NativeClock` / `Windows Time Widget`,
`WindowsTimeWidget.Settings` / `World clocks - Settings`.
PowerShell: explicitly compare `IntPtr.Zero`; cross-process edits require
`WM_SETTEXT`/`WM_GETTEXT`, not assumed `SetWindowTextW`. Capture settings client
coordinates to avoid caption offsets. DWM border-color getter previously
returned `E_INVALIDARG` despite correct rendering; don't infer failure alone.

## Build, CI, artifacts

`.github\workflows\publish.yml` publishes managed and AOT Actions artifacts on
pushes to `main` and on manual dispatch. After both builds pass, a new stable
version in `VERSION` is published as a GitHub Release from `main`. Use Windows
x64 and a tested .NET SDK pinned in CI. AOT also needs Visual Studio Desktop
development with C++ + Windows SDK; verify runner prerequisites, not end-user
installations.

From root, choose the appropriate publish command; gate its exit code:

```powershell
dotnet publish .\WindowsTimeWidget.csproj -c Release -o .\publish-compact
dotnet publish .\WindowsTimeWidget.csproj -c Release -p:PublishAot=true -o .\publish-aot
# Test each published variant; substitute publish-aot for native.
$p = Start-Process .\publish-compact\WindowsTimeWidget.exe `
    -ArgumentList '--self-test' -Wait -PassThru -NoNewWindow
if ($p.ExitCode -ne 0) { throw 'World clock checks failed' }
```

Pipeline: checkout -> select tested Windows SDK/toolchain -> publish
managed/AOT separately -> test each EXE (nonzero exits fail jobs) -> verify
nonempty output, record bytes/SHA-256 (`Get-FileHash`), review trimming/AOT
warnings -> upload distinctly named managed/native artifacts. Missing AOT
prerequisites must be explicit: never relabel managed output or silently weaken
an AOT release requirement.

Example artifact names: `WindowsTimeWidget-win-x64-managed`,
`WindowsTimeWidget-win-x64-aot`. Include EXE + usage/build provenance; exclude
`bin`/`obj`, caches, personal settings/test captures. Outputs are gitignored;
never commit binaries. Keep diagnostics private unless sharing is authorized.
Requested releases only: publish passing artifacts tied to actual revision/
version, identify managed/native, verify download contents/startup on clean
Windows without separately installed .NET.

Use trusted actions/least privilege; release-write permission only in release
job, tokens only in CI secrets. This document does not authorize creating
workflows/releases/installers/signing identities/versioning schemes.
