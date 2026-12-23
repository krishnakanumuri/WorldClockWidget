# Windows Time Widget

A lightweight offline world clock written in C# with native Win32 controls and
GDI text rendering. No WPF, WinForms, WebView, browser, network service, or
third-party packages.

## Use

Run `publish-compact\WindowsTimeWidget.exe`. Drag the widget to move it; drag its edges
or corners to resize it. The compact window has no taskbar button and adds a
blue clock icon to the Windows notification area. Right-click the widget for its
context menu, or right-click the tray icon for **Show widget**, **Settings**, and
**Exit**.
Choose **Hide to tray** from the widget's context menu to keep it running out of
the way. Clicking the tray icon shows the widget again. Close with **X**,
**Alt+F4**, or **Exit** in the context menu.

Settings lists **every time zone installed in Windows**, including its standard
Windows display name. Search by city, display name, or Windows time zone ID.
Select a zone, click **Add selected time zone**, enter a place name, and click
**Rename**. Multiple places can share a time zone. Remove or reorder places,
choose a time format, then **Save**. **Cancel** discards edits.

Choose **Vertical** for stacked clock rows or **Horizontal** for side-by-side
clock cards. Horizontal columns are measured from the actual text and fonts,
with compact padding rather than fixed-width gaps. Changing layout reshapes the widget to fit the places, within the
monitor's work area; you can still resize it afterward. When places do not fit,
use the mouse wheel, arrow keys, or Home/End to scroll along the selected layout.

**Font sizes** has separate editable selectors for **Time** (10-72),
**Places** (8-48), and **Details** (8-32), in DPI-scaled pixels. Choose a preset
or type a whole number. Row/card spacing expands for larger fonts; resize wider
if a long name or time format is ellipsized. The title and action buttons retain
their compact size. Font sizes and layout apply on **Save** and persist across
restarts; **Cancel** leaves them unchanged. Existing settings keep the original
vertical layout and font sizes.
The size-limits note appears directly below the font selectors, followed by a
single row of **Always on top**, **Run at startup**, and
**Keep visible when using Show Desktop** checkboxes.

**Theme** offers exactly five presets: **Glass**, **Midnight**, **Ocean**,
**Forest**, and **Light**. Each sets the background, clock, place-name,
date, time-zone, and heading colors together. Glass uses Windows' acrylic
backdrop where supported; the other four use their preset solid backgrounds.
The selection applies on **Save** and is remembered.

Format examples: `HH:mm:ss` (24-hour), `hh:mm:ss tt` (12-hour), or any
[.NET date/time format](https://learn.microsoft.com/dotnet/standard/base-types/custom-date-and-time-format-strings).
Long formats are ellipsized to the widget width. Dates and UTC offsets are
shown separately. Windows supplies daylight-saving rules; no online lookup is
performed. Windows lists time zones, not every city in the world: use a custom
place name for cities sharing a zone.

Enable **Run at startup** to register the widget for the current Windows user.
The setting uses the per-user `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
registry key and does not require administrator rights. **Save** adds or removes
the entry; **Cancel** leaves it unchanged.

Enable **Keep visible when using Show Desktop** to keep the widget above the
desktop when pressing **Win+D** or using Windows' Show Desktop action. This does
not enable **Always on top** or take focus away from the desktop. **Hide to tray**
still hides it explicitly. The preference applies on **Save**, is remembered
after restart, and is off for existing settings files. The widget stays in its
existing window-order band; if Windows places the desktop in the topmost band,
a non-topmost widget may remain behind it.

Position and size are saved immediately when you finish dragging or resizing
(not on every mouse movement), and again on normal exit. The next launch
restores the last saved position and size, clamped to the available monitor
work area if your displays have changed.

Settings, font sizes, layout, window position, and resized dimensions are saved atomically to
`%LOCALAPPDATA%\WindowsTimeWidget\settings.json`. Nothing is written beside the
executable. No startup registration, installer, admin rights, or Widget Canvas
installation is needed. The widget is a standalone desktop window, **not** a
Windows Widgets Board or Widget Canvas extension.

On Windows 11 versions supporting system backdrops, the window uses the
system's dark acrylic glass and rounded corners, without the native white resize
frame. Edge resizing is handled by the widget's custom chrome. Transparency follows Windows'
accessibility, energy-saving, and personalization settings. Older versions
fall back to a solid dark background. Small sizes scroll with the mouse wheel
or the Up/Down/Home/End keys; the scroll indicator stays unobtrusive.

## Resource use

The UI thread blocks in the Windows message loop between messages. A single
`WM_TIMER` is aligned to the next wall-clock second and re-armed after each tick,
so delays do not accumulate. It does not busy-wait, create background polling
threads, request high-resolution system timers, or access the network.
Only visible clock rows are formatted. Formatting uses stack buffers, and
horizontal text measurements are cached until settings, DPI, or the date changes.
Native drawing resources are released. Timers stop while minimized, hidden to
the tray, or suspended; showing the widget refreshes it from the current clock.

**Zero CPU use is not possible while updating a display.** Expect brief work
once per second. Memory includes either the small Native AOT runtime or, for a
self-contained managed publish, the bundled .NET runtime. The managed single-file
build extracts its native runtime files into the standard .NET bundle cache
on first launch; this is not a dependency the user must install.

## Build

Requires Windows 10/11 x64 and the .NET 10 SDK or a compatible newer SDK.

```powershell
dotnet publish .\WindowsTimeWidget.csproj -c Release -o .\publish-compact
```

This makes a trimmed, compressed, **self-contained single executable**; the
target PC does not need .NET installed.

The same source is Native AOT-compatible. Publishing AOT additionally needs
Visual Studio's **Desktop development with C++** toolchain and a Windows SDK:

```powershell
dotnet publish .\WindowsTimeWidget.csproj -c Release -p:PublishAot=true -o .\publish-aot
```

No compiler or SDK needs to be installed on a PC that only runs the result.
Neither build uses third-party NuGet packages; publishing restores Microsoft's
runtime, linker, or AOT tooling packs as needed.

## Focused checks

```powershell
$process = Start-Process .\publish-compact\WindowsTimeWidget.exe -ArgumentList '--self-test' -Wait -PassThru -NoNewWindow
if ($process.ExitCode -ne 0) { throw 'World clock checks failed' }
```

Checks cover 12/24-hour formatting, invalid settings, complete Windows time zone
enumeration, half/quarter-hour offsets, DST transitions, date rollover, font-size
validation, legacy-settings compatibility, all five themes, and layout/settings serialization.
They also check native clock-icon creation and cleanup, without modifying saved settings.

## GitHub Actions artifacts and releases

Every push to `main` (including a merged pull request) runs the publish workflow;
it can also be started manually from the Actions tab. Separate Windows x64
managed and Native AOT jobs publish and run the executable's self-test before
uploading an Actions artifact. An AOT job fails if its required toolchain is
unavailable; it never substitutes the managed executable. Inspect the publish
logs for trimming or AOT warnings. Download the artifacts from the workflow run
in **Actions**. Each contains the executable, this README, and `build-info.txt`
with its revision, SDK, byte size, and SHA-256. Artifact names include the run
number, which identifies a build but is not a product version. Actions artifacts
are subject to repository retention settings.

To publish a release, increment the stable `major.minor.patch` value in
`VERSION` and merge it to `main`. The initial version was `0.1.0`; the current stable version is `0.2.0`. After both
builds and self-tests pass, the workflow creates the corresponding `v`-prefixed
tag and GitHub Release, attaching separately named managed and Native AOT EXEs
and their build information. Versions already released or older than an
existing stable version tag are skipped. A manual workflow run on `main` can
publish an unreleased version; rerun the original workflow to retry a failed
release for the same commit. Runs on other branches never publish releases.
Release creation requires Actions to have repository contents write permission.

GitHub's
[generated release notes](https://docs.github.com/repositories/releasing-projects-on-github/automatically-generated-release-notes)
summarize merged pull requests and contributors between tags; use meaningful PR
titles or squash-merge commit messages, and optionally categorize PRs by label.
If notes must be generated from individual commit messages instead, adopt a
convention such as Conventional Commits and a changelog generator.
