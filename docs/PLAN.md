# OpalShell plan

OpalShell is a new desktop shell for Windows 11, built in C# on .NET 10, reusing selected MacDock code under its MIT licence.
Based on MacDock commit `592fb6f` (v3.4.1): 432 C# files, about 131,000 lines.

## Goals

1. **Performance:** quick start, near-zero CPU when idle, smooth animation.
2. **Clean code:** small modules with tests.
3. **Fewer features:** do the core shell well.
4. **Customization:** themes, layouts and per-feature settings.
5. **Own product:** own name, look, icons, updates and signing.

Each file below was sorted by its name, header comment and references to other classes, not by a full read. Confirm the choice when porting it.

## Scope

| Release | Features |
|---|---|
| **Prototype** | Dock only: pinned and running apps, magnification, reorder, one theme |
| **Version 1** | Dock, menu bar, app launcher with search, window previews, themes, Settings |
| **Later** | Status island, quick controls, window overview, touchpad gestures, a few widgets |
| **Not planned** | Everything under "Drop" |

## Architecture

The prototype has four projects. Split them further only when a feature needs it.

| Project | Contains | May depend on |
|---|---|---|
| `Core` | Layout, dock items, settings, themes. No Windows calls. | Nothing |
| `Platform` | Windows APIs: windows, icons, later taskbar, audio, Wi-Fi | `Core` |
| `App` | Startup, the dock window, drawing | Both |
| `Tests` | Tests for `Core` | `Core` |

Later: one project per feature, a rendering project, and a WinUI 3 settings app.

Rules:

- A disabled module creates no windows, timers or threads.
- Use Windows events before timers. MacDock creates timers in about 197 places.
- No slow work on the UI thread.
- No empty `catch` blocks. MacDock has about 500.
- No network access in version 1, except an update check the user can turn off.

### Settings and themes

- One versioned JSON settings file, checked on load, with automatic backup.
- Themes are separate JSON files: colours, corner radius, blur, icon size, spacing, animation speed.
- Profiles save a complete layout and can be imported or exported.
- Themes contain data only, never code, so sharing them is safe.

Done so far: live theme switching, the user's own themes, and profiles with pins and theme. Still to do: a Settings window.

## What to reuse

Copy one file at a time, only when a feature needs it. Remove links to MacDock's forms, add tests, then use it.

### For version 1 (16 files, about 2,900 lines)

| Need | MacDock files |
|---|---|
| Window and system helpers | `Win32.cs`, `Dpi.cs`, `Snap.cs`, `DockClamp.cs` |
| App and icon discovery | `AppInfo.cs`, `ShellIcons.cs`, `IconDisk.cs`, `DockScan.cs`, `Pwa.cs` |
| Menu bar tray icons | `TrayIcons.cs` |
| Recycle Bin and drag and drop | `Trash.cs`, `SafeDrop.cs`, `DockDrop.cs` |
| Paths, backups, GPU choice | `AppPaths.cs`, `SettingsStore.cs`, `GpuChoice.cs` |

`DockScan.cs` is tied to the dock window and needs the most separating.

Two important parts sit inside `MacDock.cs` and must be extracted:

- `TaskbarControl` (from line 506): hides and restores the Windows taskbar.
- Window listing and app matching (around line 3918).

### For later releases (15 files, about 4,300 lines)

| Need | MacDock files |
|---|---|
| Notifications and media | `Notifications.cs`, `MediaStart.cs`, `MusicApps.cs` |
| Sound and brightness | `AppVolume.cs`, `MonitorBrightness.cs` |
| Wi-Fi, Bluetooth, power | `Wifi.cs`, `BtScan.cs`, `Devices.cs`, `BatterySaver.cs` |
| Windows settings | `SysNative.cs`, `SettingHandler.cs` |
| Touchpad | `Touchpad.cs`, `GestureRecognizer.cs` |
| Weather and system readings | `WeatherData.cs`, `SystemInfo.cs` |

## What to rewrite

Use these as a reference for behaviour, not as code to copy.

| Area | MacDock files | Why |
|---|---|---|
| Dock | `MacDock.cs`, `MinimizedDock.cs` | Startup, input, drawing and settings are mixed in one 4,070-line file |
| Menu bar | `TopBar.cs`, `StatusIcons.cs`, `BarDrag.cs` | Drawing and logic are mixed |
| Launcher | `MissionControl.cs`, `Launchpad*.cs`, `Spotlight.cs` | Shares one large class with the window overview |
| Previews | `WindowPreview.cs` | Small; keep the Windows thumbnail approach |
| Settings | `Settings.cs`, `Set*.cs` | Hand-drawn controls; WinUI 3 supplies these |
| Drawing | `Anim.cs`, `GpuSurface.cs`, `LiveBlur.cs`, `Typography.cs` | Replace with one GPU path; `LiveBlur.cs` is a useful reference |
| Installer | `installer/`, `Updater.cs` | Needs your own identity and signature checks |

Later, if wanted: the island (`Island*.cs`), Control Center (`Cc*.cs`, `Panels.cs`), desktop widgets (`Desk*.cs`) and minimize animation (`Genie*.cs`).

## What to drop

| Feature | MacDock files |
|---|---|
| File transfer | `LocalSend*.cs`, `PhoneShare*.cs`, `AirDrop*.cs`, `NekoDrop.cs`, `CcShare.cs` |
| Assistant and AI shortcuts | `Siri*.cs`, `*AiApps*.cs` |
| Dictation | `Dictation*.cs` |
| PC Manager and uninstaller | `PCManager*.cs`, `Uninstall*.cs` |
| Built-in apps | `CalculatorApp.cs`, `CalendarApp.cs`, `NotesApp.cs`, `RemindersApp.cs`, `TaskMgr*.cs`, `Sticky*.cs`, `QuickNotes*.cs` |
| Capture and file tools | `Rec*.cs`, `Capture*.cs`, `Shot*.cs`, `ImageTool*.cs`, `Pdf*.cs`, `QuickLook*.cs` |
| Emoji and avatars | `Emoji*.cs`, `Memoji*.cs`, `Avatar*.cs` |
| Wallpaper and screensaver | `Wp*.cs`, `Wallpapers.cs`, `Aerial.cs`, `Screensaver*.cs` |
| Other | `StageManager.cs`, `StageStrip.cs`, `WindowTheme.cs`, `PhoneLink*.cs`, `Lenovo*.cs`, sports and stock widgets |
| Rust port | `mac-dock-rs/` |

## Licence and branding

- Include MacDock's `LICENSE` text in the new repository and in the app's "Third-party licences" page.
- Record the source file and commit for every ported file.
- Don't copy `icons/`, `dark-icons/`, or the MacDock name and logo.
- Don't copy `SiriLight.cs`: it is adapted from another project whose licence hasn't been checked.
- Avoid Apple's names and artwork. Use neutral names such as "launcher" and "status island".
- Get legal advice before selling it.

## Milestones

Move on only when the current milestone meets its "done when".

| # | Milestone | Done when |
|---|---|---|
| 0 | **Decide:** name, final scope, baseline measurements | Name chosen; MacDock's numbers recorded below |
| 1 | **Foundation:** new repository, projects, CI, licence notices | A clean checkout builds and passes tests in CI |
| 2 | **Dock prototype** | Used daily for a week with no crash, and it beats the baseline |
| 3 | **Go or no-go** | Written decision to continue, change approach, or stop |
| 4 | **Settings and themes** | Two themes switch live; a profile survives export and import |
| 5 | **Menu bar, launcher, previews** | Each can be turned off and then uses no resources |
| 6 | **Release:** installer, signing, updates | Signed install, update and uninstall work on a clean PC |

### Baseline

Measure on the same PC, after a restart, with the same pinned apps. Take the middle of five runs.

| Measure | MacDock | Target for the prototype |
|---|---|---|
| Start to visible dock | Not measured | At least 30% faster |
| Memory after 5 minutes idle | Not measured | At least 50% lower |
| CPU over 5 minutes idle | Not measured | Under 0.5% |
| Dropped frames during magnification | Not measured | Under 1% at the monitor's refresh rate |

The prototype does far less than MacDock, so beating it is a minimum. Turn off MacDock's optional features for a fairer comparison. Measure again at milestone 5.

## Main risks

| Risk | Response |
|---|---|
| Taskbar stays hidden after a crash | Build and test the restore path first, including after a forced stop |
| Windows updates break undocumented behaviour | Keep it all in `Platform`; let features fail without taking down the dock |
| WinUI 3 or Native AOT doesn't suit the overlay windows | Test in the prototype. Use WinUI 3 only for Settings; treat Native AOT as optional |
| Scope grows back | New features wait until version 1 ships |
| Antivirus warnings | Sign releases, avoid global keyboard hooks where possible |

## Decisions made

- Name: OpalShell. Check GitHub, domains and trademarks for conflicts before publishing.
- Free and open source, MIT licence.
- Windows 11 only.
- The "Drop" list stands for now.
- The Windows taskbar stays untouched until restoring it is proven reliable.
- The look is OpalShell's own, not a copy of macOS.
