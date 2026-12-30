# OpalShell plan

OpalShell is a new desktop shell for Windows 11, built in C# on .NET 10, reusing selected MacDock code under its MIT license.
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

The prototype has five projects. Split them further only when a feature needs it.

| Project | Contains | May depend on |
|---|---|---|
| `Core` | Layout, dock items, settings, themes. No Windows calls. | Nothing |
| `Platform` | Windows APIs: windows, icons, later taskbar, audio, Wi-Fi | `Core` |
| `Settings` | The Settings window (WPF) | `Core`, `Platform` |
| `App` | Startup, the dock window, drawing | All of these |
| `Tests` | Tests for `Core` | `Core` |

Later: one project per feature, and a rendering project.

The Settings window uses WPF, not WinUI 3 as first planned. WPF comes with .NET, so there is still no package to depend on, and it has a Windows 11 style. The window runs as a second `OpalShell.exe` while it is open, so the Dock never loads WPF. It changes the settings file, then sends the Dock a message to read it again.

Rules:

- A disabled module creates no windows, timers or threads.
- Use Windows events before timers. MacDock creates timers in about 197 places.
- No slow work on the UI thread.
- No empty `catch` blocks. MacDock has about 500.
- No network access in version 1, except an update check the user can turn off, and lyrics, which are off until the user turns them on.

### Settings and themes

- One versioned JSON settings file, checked on load, with automatic backup.
- Themes are separate JSON files: colors, corner radius, blur, icon size, spacing, animation speed.
- Profiles save a complete layout and can be imported or exported.
- Themes contain data only, never code, so sharing them is safe.

### Languages

- Icon packs are folders of images with a `pack.json`: only pictures and text, never code. See the [guide](ICON-PACKS.md).
- One flat JSON file for each language in `languages/`, with a name and a text on each line. The English file is also inside the program, so there is always something to show.
- A text that can't be used, for example because a placeholder is missing, is replaced by the English one when the file is loaded. A bad file can't break a menu.
- One English file is read at every start and one more for another language. The published package started in 268 ms in English and 272 ms in French, which is within the usual variation.
- Layouts are written for left to right and mirrored as a whole in `Core` for the other languages, so there is one set of positions to maintain.

## What to reuse

Copy one file at a time, only when a feature needs it. Remove links to MacDock's forms, add tests, then use it.

### For version 1 (16 files, about 2,900 lines)

| Need | MacDock files |
|---|---|
| Window and system helpers | `Win32.cs`, `Dpi.cs`, `Snap.cs`, `DockClamp.cs` |
| App and icon discovery | `AppInfo.cs`, `ShellIcons.cs`, `IconDisk.cs`, `DockScan.cs`, `Pwa.cs` |
| Menu bar tray icons | None. `TrayIcons.cs` clicks the taskbar for the user, so OpalShell has its own: see [Menu bar](#menu-bar) |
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

Use these as a reference for behavior, not as code to copy.

| Area | MacDock files | Why |
|---|---|---|
| Dock | `MacDock.cs`, `MinimizedDock.cs` | Startup, input, drawing and settings are mixed in one 4,070-line file |
| Menu bar | `TopBar.cs`, `StatusIcons.cs`, `BarDrag.cs` | Drawing and logic are mixed |
| Launcher | `MissionControl.cs`, `Launchpad*.cs`, `Spotlight.cs` | Shares one large class with the window overview |
| Previews | `WindowPreview.cs` | Small; keep the Windows thumbnail approach |
| Settings | `Settings.cs`, `Set*.cs` | Hand-drawn controls; WPF supplies these |
| Drawing | `Anim.cs`, `GpuSurface.cs`, `LiveBlur.cs`, `Typography.cs` | Replace with one GPU path; `LiveBlur.cs` is a useful reference |
| Installer | `installer/`, `Updater.cs` | Needs your own identity and signature checks |

Later, if wanted: the island (`Island*.cs`) and Control Center (`Cc*.cs`, `Panels.cs`). The desktop widgets (`Desk*.cs`) have a [plan](#desktop-widgets). The minimize animation (`Genie*.cs`) is being [built](#genie-effect) for 1.0.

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

## License and branding

- Include MacDock's `LICENSE` text in the new repository and in the app's "Third-party licenses" page.
- Record the source file and commit for every ported file.
- Don't copy `icons/`, `dark-icons/`, or the MacDock name and logo.
- Don't copy `SiriLight.cs`: it is adapted from another project whose license hasn't been checked.
- Avoid Apple's names and artwork. Use neutral names such as "launcher" and "status island".
- Get legal advice before selling it.

## Phases and progress

Tasks, order and progress are in the [roadmap](ROADMAP.md). This file keeps the reasons and decisions.

### Baseline

Measured on 25 December 2026: Core i7-8700, Intel UHD 630, 1920×1080 at 60 Hz, six matching pinned apps, same icon size and magnification. OpalShell was at commit `f5f036d`, before window previews.

| Measure | OpalShell | MacDock, dock only | MacDock, normal features | Target | Met |
|---|---|---|---|---|---|
| Start to visible dock | 0.32 s | 0.52 s | 0.59 s | At least 30% faster | Yes, 37% |
| Start to fully drawn dock | 0.94 s | 2.32 s | 2.59 s | None | |
| Private memory after 5 minutes | 28 MB | 221 MB | 236 MB | At least 50% lower | Yes, 87% |
| CPU when idle, of one core | 0.14% | 4.3% | 10.6% | Under 0.5% | Yes |
| Frames missed during magnification | 0.1% | 0.1% | 0.1% | Under 1% | Yes |
| CPU during magnification, of one core | About 4% | About 19% | About 21% | None | |

How it was measured, and its limits:

- Startup is the middle of five runs and frames the middle of three. Idle CPU is one run of four minutes per setup, while the PC was in light use.
- Programs were already in Windows' file cache. Startup after a restart has not been measured.
- "Met" compares with the dock-only setup: menu bar, island, widgets and previews off. MacDock still loads code for features OpalShell doesn't have.
- MacDock 3.4.1 (`592fb6f`) was built with its file sharing and Explorer menu entries removed, and its taskbar hiding and genie effect off. This can only make it lighter.
- MacDock keeps at least 150 MB in memory on purpose, so private memory is compared, not the working set.
- The compositor's own CPU use during magnification was similar for both, about 11–20% of one core.

The comparison with the menu bar and launcher on is under [Menu bar](#menu-bar).

### App launcher

Measured on 26 December 2026 on one Windows 11 PC, with 167 apps, at 100% scale. "Before" is commit `0980b24`.

| Measure | Launcher off | Before | Now | Target | Met |
|---|---|---|---|---|---|
| Private memory, before the first opening | 25 MB | 67 MB | 30–31 MB | None | |
| Private memory, after 12 to 50 openings | | 67 MB | 37–43 MB | No growth | Yes |
| Shortcut to first visible change | | 0.07 s | 0.07 s | Under 0.2 s | Yes |
| Shortcut to the end of the opening animation | | 0.19 s | 0.19 s | None | |
| CPU when idle, of one core | Under 0.01% | 0.01% | Under 0.01% | Under 0.5% | Yes |

- Windows caused the difference. For icons larger than 48 pixels it keeps a copy of 256 x 256 pixels of each, 36 MB in all, for as long as the process lives. Discarding its image lists didn't free it.
- So a second `OpalShell.exe` loads the launcher's icons and then ends. It runs for about 4 seconds after the start, uses up to about 70 MB meanwhile, and runs again for new apps or another icon size. The icons are the same, pixel for pixel. If it crashes, only the icon it was loading is replaced by a plain one.
- Times are the middle of 12 openings before and 50 now; the slowest first change took 0.09 s. Idle CPU is the middle of a few samples of 10 seconds while the PC was in light use; one sample with the launcher off reached 2.6%.
- Opening it right after signing in, before the icons are ready, was not measured. They then appear as they load.

### Menu bar

Measured on 26 December 2026 on the same PC as the baseline, now with two screens. OpalShell had the Dock, launcher and menu bar on. MacDock 3.4.1 had its normal features on, which include its menu bar, island and widgets.

| Measure | OpalShell | MacDock | Target | Met |
|---|---|---|---|---|
| Start to visible dock | 0.46 s, now [0.32 s](#startup) | 0.53 s, now 0.51 s | At least 30% faster | Now, 37% |
| Start to fully drawn dock | 1.02 s | 2.39 s | None | |
| Private memory after 2 minutes | 38 MB | 230 MB | At least 50% lower | Yes, 83% |
| CPU when idle, of one core | 0.10% | 7.0% | Under 0.5% | Yes |
| Frames missed during magnification | 0.1–0.4% | 0.1–1.5% | Under 1% | Yes |
| CPU during magnification, of one core | About 3–4% | About 27–39% | None | |

- Startup is the middle of five runs, and frames are three runs. Idle CPU is one run of one minute each, with the PC in use for 6–8% of it. The baseline used four minutes, and memory after five.
- The first start after a build took 2.3 s. It is one of the five, so it doesn't change the middle one.
- At first the Dock took 0.68 s to show, because the menu bar was made before the Dock was drawn. Now the bar comes after it.
- With only the Dock on, it took 0.42 s to show, against 0.32 s in the baseline. See [Startup](#startup).

How it works, where that isn't obvious:

- **Tray icons.** Programs send them to the first window with the taskbar's class name. OpalShell puts a hidden one in front, and passes every message on to the real taskbar, which stays complete. This was chosen over MacDock's `TrayIcons.cs`, which presses keys and clicks the mouse for the user.
- While Start or quick settings is open, Windows moves its taskbar to a layer other programs can't reach. Changes to icons in that time are missed until the program sends the next one.
- **Quick settings.** Windows opens the panel without giving it the keyboard, and then it doesn't close by Esc or a click elsewhere. Only the window in use may pass the keyboard on, so a click on those buttons activates the bar, which it otherwise never does.
- **Brightness.** A separate screen is asked through its cable (DDC/CI), which takes about 0.1 s and sometimes fails. So it has a thread of its own, asks again if there is no answer, and sends only the latest value while a slider moves. A laptop's own screen goes through Windows (WMI).
- **System information.** Windows has no event for it, so this is the one item that is read on a timer. Counted in processor cycles, the whole bar used about 0.1% of one core with it on. Windows' own CPU time showed up to 1.4%: it counts in steps of 16 ms, and the timer starts just after a step.
- **Menus.** They are Windows' own, so the keyboard and screen readers work as usual, but OpalShell draws what is in them.

### Status island

MacDock's island has about 25,000 lines in more than 100 files. OpalShell takes the idea and none of the code, and adds one use at a time: music, then a timer, then notifications.

- **It is an item of the menu bar**, not a window of its own above everything. So it reserves no extra space, hides for full-screen apps, and works with the keyboard and screen readers like the other items. It shows only when there is something to show.
- **Music** comes from the player that Windows' own media keys go to. Windows says when something changes, so nothing is read on a timer. While the panel is open and music plays, a timer counts the seconds. If you pause while another player is playing, Windows goes to that one, and so does the island.
- **Shuffle and repeat** show only if the player tells Windows that it has them. Many don't. The volume in the panel is the PC's, as in the sound panel: Windows doesn't say which sound belongs to which player. One turn of the wheel is one track, until it has rested for 0.3 s, because a touchpad goes on turning after the fingers have left it.
- **Size and movement.** After 3 s of pause only the wave is left, as five dots, but not while the pointer, the keyboard or the panel is on it. Each part of the island has a frame that stays while its text is drawn again. Windows' compositor moves and resizes it from wherever it is, so a change in the middle of another one doesn't jump, and OpalShell itself draws nothing while it moves. The seconds of the timer change without fading.
- **Lyrics** come from LRCLIB, which is free and needs no account. They are off by default, because the service learns what is played. It gets the artist, title and length, 2 s after a track has begun, so skipped tracks are not sent. Tracks without an album are not sent either: browsers report the title of every video, but only songs have an album. A few music apps give no album and so get no lyrics. Only lyrics with times are used. The next line is waited for with one timer, so nothing is polled. Up to 50 answers are kept in memory, and after an error it asks nothing for a while.
- **The timer** is set from the calendar or a right-click on the bar, because the island is hidden while it has nothing to show. It wakes up once a second while it runs, and not at all while it is paused. It is kept in memory only, so it ends with OpalShell. The timer comes before the music: if the middle of the bar gets narrow, the title of the music shrinks first.
- **Notifications** are read through Windows' own listener, which the user can turn off in the privacy settings. Its event for new ones fails with "Element not found" in a program without a package. So OpalShell listens to the log Windows keeps of delivered notifications, which has no text in it, and then reads the new one. In a test the island showed it about 0.25 s after it was sent. If a Windows update changes that log, notifications stop showing here, and nothing else is affected.
- A notification can only be opened by opening its app: Windows doesn't let another program press its buttons. Nothing is saved, and nothing in it is written to the log.
- **Device alerts** use Windows' own events, so nothing is polled. One shows at a time, for 4 seconds, and at most three wait. The same device doesn't say the same again within a minute, for connections that come and go. The battery level of Bluetooth devices isn't shown yet.
- **Microphone and camera.** Windows' registry has a list of when each app last used them, but Windows build 26300 no longer fills it in. So OpalShell asks the sound service which recordings are running, and Media Foundation's activity monitor which cameras are. Both say when something changes, so nothing is polled, no sound is heard and no camera is opened. In a test the island showed a recording about 0.3 s after it began. Every recording input counts, also one that isn't a microphone, such as "Stereo Mix". A program that always listens, such as a voice changer, shows all the time. The camera part has not been tried with a real camera yet.
- **The wave** beside the title moves while music plays. Windows' compositor works it out by itself, so OpalShell does nothing meanwhile, but the screen is drawn again all the time. In a test at 60 Hz that took about 3% of the graphics card, and 2 to 11% of one processor core in Windows' own process. In a pause it stops completely. It doesn't follow the real sound: for that, OpalShell would have to listen all the time.
- **Left out:** everything under [What to drop](#what-to-drop).

### New options and controls

Planned on 28 December 2026. All the steps are built. The tasks are in the [roadmap](ROADMAP.md), in phases 3, 5 and 7.

**Order of work.** Each step is useful by itself, and the risky parts come last:

1. The small options: date format, first day of the week, accent color, and the delays of the Dock. **Built.**
2. Hiding when a window overlaps, first for the Dock and then for the menu bar, with the bar's sizes. **Built.**
3. The parts that all the larger panels need.
4. Sound, then the keyboard, then Bluetooth, then the network.
5. The mobile hotspot, and adding pins from the taskbar.

**Options.** What the settings file has now keeps its meaning.

| Option | Choices | Default | Before |
|---|---|---|---|
| Date and time in the bar | The region's own, a few ready-made formats, or your own | The region's own | The region's own |
| First day of the week | Same as Windows, Sunday, Monday, Saturday | Same as Windows | Same as Windows |
| Accent color | From the theme, from Windows, or your own | From the theme | From the theme |
| Hide the Dock | Never, when a window overlaps it, always | Never | On or off |
| Delay before it shows | 0 to 2,000 ms | 100 ms | 80 ms, fixed |
| Delay before it hides | 0 to 2,000 ms | 800 ms | 600 ms, fixed |
| Show the Dock while the desktop is in use | On, off | Off | No |
| Show the Dock while the launcher is open | On, off | Off | No |
| Size of the bar's items | 14 to 32 px; the bar grows with them | 16 px | Fixed |
| Space between the bar's items | 4 to 24 px | 8 px | Fixed |
| Hide the menu bar | Never, when a window overlaps it, always | Never | Never |

- **Date format.** Written as in `ddd D MMM, yy | hh:mm A`, which gives "Mon 28 Dec, 26 | 02:05 PM". The names of days and months stay in the region's language. Settings shows the result while you type. A format without a time or a date is fine, but there are no seconds, because the bar would then have to be drawn every second instead of every minute.
- **Accent color.** It is what marks the active app, sliders, switches and the selected item. Text on it turns black or white, whichever is easier to read. A color that would be hard to see on the theme is moved toward the color of its text, until the contrast is 3 to 1. Windows' contrast themes always win.
- **When a window overlaps.** Windows has events for windows that move, so nothing is polled. They come very often during a move, so they are only listened to while this option is on, and looked at a few times a second at most. Only visible windows on the same screen count. On 28 December 2026, this took no CPU while nothing moved, 0.8% of one core with 1,000 simulated pointer events a second, and 1.6% while a window was moved all the time.
- **Showing a hidden Dock when it is wanted.** **Built.** The desktop is in use when it is the window in front. The taskbar can stay in front after the last window has gone, so then the Dock looks whether any window is left. OpalShell's own panels change nothing, or opening one on the desktop would hide the Dock. This uses the events for windows that open, close and come to the front, which OpalShell follows anyway. Both switches work with either way of hiding, and show the Dock on every screen that has one.
- **The bar's sizes.** The size is that of an icon, and texts keep their proportion to it. The space is only that between items. At first it was also that above and below, but then it changed the height of the bar, which only the size should do. Panels keep their own size. While a slider moves, the bar grows over the windows, and they get out of its way only when the value is saved. Otherwise all of them would change their size at every step.
- **A menu bar that hides** gives its space back, or windows would keep clear of an empty strip. It returns when the pointer rests at the top edge, with the same delays as the Dock, and while the keyboard or one of its panels is in use. It also shows when the timer is over, so that the sound has an explanation. While it is hidden, the top 2 pixels of the screen (at 100%) belong to it, so a click there does nothing.
- **Reserving space again** did nothing while tray icons were on: Windows shares memory for it with the first taskbar it finds, which is then OpalShell's own hidden one. That one now steps behind the real taskbar for a moment. App bars of other programs still have this problem while tray icons are on.
- **Pins from the taskbar.** Windows has no supported way to read them. Desktop apps leave a shortcut in a known folder, but on the PC used here the pinned Store app was only in a registry value without a documented format. So OpalShell shows what it found and lets the user choose what to add. It never removes a pin. **Built.** In the registry value, OpalShell looks only for names that have the form of a Store app's, and keeps those that Windows knows. The place of each name gives the order. A shortcut becomes the app that it opens. If it opens something else, such as a folder or an app with a document, the Dock pins a copy kept in OpalShell's `shortcuts` folder, because Windows deletes its own when it is unpinned. Reading takes about half a second, and happens only when the window opens.

**Panels.** What they show follows the reference pictures. The look is OpalShell's own, and every panel works with the keyboard, screen readers, and languages written from right to left.

| Panel | New | Now |
|---|---|---|
| Keyboard | Each language with the name of its layout below it, and the one in use marked | A menu with both on one line |
| Bluetooth | Paired devices with their kind and whether they are connected, devices nearby, pairing | A switch and the connected devices |
| Network | Adapters with their address and a button to copy it, a Wi-Fi switch, networks nearby, the hotspot | Windows' quick settings |
| Sound | The microphone, all output and input devices, and a page for each device with the volume of every app | The volume of the device in use |

- **Shared parts first.** The panels need sections, a page with a way back, a list that scrolls, and the switch that is now inside the Bluetooth panel. They are built once, in `PanelWindow` and `ControlPanel`. **Done:** the Bluetooth panel uses the list and the switch, and the sound panel the sections and pages. Esc, Backspace and the mouse's back button go back a page.
- **Sound.** Apps' volumes and the list of devices come from Windows' documented sound service, with events. **Choosing the device in use does not:** there is only `IPolicyConfig`, which many programs use but Microsoft doesn't document. It stays in one file, and if it stops working, a click on a device opens Windows' settings instead. A device has two roles, as in the picture: music and calls. **Built.** A click on a device uses it for both, and its page can choose one of them. Everything is read again only when Windows says that something changed, on a thread that ends when the panel closes. On 28 December 2026, idle CPU was the same with the panel open and closed.
- **Keyboard.** **Built.** Windows can put the old keyboard back when the window that is typed in comes to the front again, so OpalShell asks for the new one before and after its panel closes. If Windows refuses, because the app runs as administrator, the panel says so.
- **Bluetooth.** Looking for devices nearby takes power and disturbs the radio, so it happens only while the panel is open. Devices without a name are hidden behind **Show devices without a name**. **Built**, except for connecting. A click on a paired device opens Windows' settings. Devices show as they are found, as Windows takes 30 seconds to say that it has looked everywhere. In short tests on 28 December 2026, OpalShell took between 1% and 5% of one core while looking, and about 1% with the panel closed and music playing. A device that wants a code typed on the PC is left to Windows' settings. Pairing shows Windows' code to compare when the device wants one. With a real phone, Windows never said how that ended, and then refused every other try. So OpalShell also watches whether the device is paired, stops waiting after 40 seconds, and gives Windows time to end an earlier try, which takes it about 5 seconds. Windows has no general way to connect a paired device: sound devices can probably be asked to, and others connect by themselves when they are used. This has to be tried with real devices.
- **Wi-Fi.** Since version 24H2, Windows tells a program about networks nearby only if the user lets [desktop apps use the location](https://learn.microsoft.com/windows/win32/nativewifi/wi-fi-access-location-changes). Without that, the panel says why the list is empty, and has a button for that page of Windows' settings. The switch and the wired connection work anyway. **Built.** The panel asks Windows to look around when it opens and every 15 seconds, and stops when it closes. On 28 December 2026, a test build used about 2% of one core with the panel open and 0.4% after it closed. Connecting and the switch have only been tried with pretend answers.
- **Wi-Fi passwords** go straight to Windows. OpalShell never saves them or writes them to its log. If connecting fails, what Windows had saved for that network is put back, so a wrong password is not tried again and again. A panel that is closed while connecting waits up to 45 seconds for the result, only for that. Networks that need a user name or a certificate open Windows' settings.
- **Adapters** made by programs, such as virtual machines, are left out unless they are the connection in use.
- **Hotspot.** Microsoft's documentation asks for a permission that only packaged apps can have. On the PC used here, a program without a package could still read the hotspot's state. **Built, and Windows allows it without that permission:** on 28 December 2026 it went on in 1.2 seconds and off in about 2 on the PC used here, while the wired connection kept its internet. No device has connected to it yet. If Windows refuses on another PC, the panel says so and shows a line that opens Windows' settings. Windows has no event for changes, so the panel reads the state every 15 seconds while it is open. OpalShell never reads the hotspot's password.
- **Quick settings stay** for the battery, and are in the right-click menu of the network.

**Measured** on 28 December 2026 on the same PC with two screens, while a video or music played. Counted in processor cycles, in seconds without any input.

| What was on | CPU when idle, of one core |
|---|---|
| Only the Dock, local build, in its first minute | Under 0.01% |
| Every option except the four below, package, third minute | 0.31% |
| The copy in daily use, local build, with the menu bar, tray icons, lyrics and the taskbar hidden, but not the genie effect | 0.49% |

- **Left out of the second row:** tray icons, lyrics, the search for updates and hiding the taskbar, because another copy was running beside it.
- **The margin is small.** The target is 0.5%. Most of it goes to the status island, as the player reports its place every second, and to the system information.
- **The first two minutes cost more,** 1 to 2%, because .NET compiles the code it uses often once more.
- **While the PC is in use** with every option on, it was 2 to 4%. In one sample, about half of that was the genie effect, which follows the pointer.
- **Panels:** the music and network panels left four handles behind each time, through their timers. Now 100 openings leave none. The other panels had no leak.
- **Windows that were never seen** made the Dock read all windows again when they closed, once a second while something played. That no longer happens.

**What must stay true:** nothing runs for a panel that is closed, idle CPU stays under 0.5% of one core, and a refusal by Windows is shown in plain words instead of being ignored.

### Network speed and weather in the menu bar

Planned and built on 29 December 2026. Both are off by default, also for people who update.

**Network speed** is two items, download and upload. **Built.**

- **Changed later the same day:** processor, memory, drive, download and upload were parts of one item, and are now items of their own. Each can be moved, turned off and hidden by itself. They are still read together, and all open the same panel. Older settings keep what they showed and where.
- **Each number starts right after its symbol.** The room kept for longer numbers is after it, so it is clear which symbol a number belongs to. Room is kept for two digits, so at 100% the items to the left move a little.

- **In the bar:** such as "↓ 2.4 MB/s" and "↑ 120 KB/s", in bytes, as browsers show downloads. Its width stays the same, or the items beside it would move with every reading.
- **In the panel:** both speeds and the name of the connection. A total was planned too, but Windows doesn't say since when it has been counting, so the number would mean little.
- **How it is read:** Windows counts the bytes of each adapter, and `Network.cs` already asks for that record. The speed is the difference between two readings, at the times when the system information is read anyway: every five seconds, or every second while the panel is open. So there is no new timer.
- **Only the connection in use** counts. Adding up all adapters would count the same bytes twice with a VPN or a virtual machine. When the connection changes, the first reading shows nothing instead of a wrong speed.
- Windows is asked only for totals. OpalShell doesn't see which program or website they belong to.
- **Measured** on 29 December 2026, with only the system information and the clock in the bar: 0.07% of one core with the speed and 0.06% without, the middle of 11 samples of 5 seconds each.

**Weather** is an item of its own beside the system information, in the same group, because it has a different panel and source. It can be turned off and moved like the others. **Built.**

- **In the bar:** a symbol and the temperature.
- **On click:** a panel with the weather now, the next hours and the next days, the place, and the time of the forecast. The right-click menu has **Refresh the weather**, at most once a minute, and the page in Settings.
- **Celsius or Fahrenheit** follows the region, and can be changed in Settings.
- **One forecast for both.** The menu bar and the [weather card](#desktop-widgets) use the same place and the same hourly request, so having both sends nothing more. What is sent, the terms and the daily limit are described there.
- **Off until a place is chosen.** Items that a settings file doesn't mention are on, except this one. The user types a name in Settings and chooses from what the service finds, because many places share a name. Choosing one on the page of the menu bar turns the weather on there. Choosing one on the page of the widgets doesn't.
- **Without an answer** it tries again after 1, 5 and 15 minutes, and then once an hour. If the service refuses, it waits an hour at once. Meanwhile the bar shows what the last forecast expected for this hour, for up to a day.
- **The forecast is kept in memory only**, so it is asked for again when OpalShell starts. The place is in the settings file, rounded to about a kilometer, and never in the log.
- **For the card:** `WeatherStatus` and `WeatherReport` serve [both](#the-weather).
- **Measured** on 29 December 2026: the idle CPU was the same with and without it, and 120 openings of the panel left no handles or memory behind. It took about 7 MB of private memory, most of it probably .NET's code for the internet.
- **Not tried yet:** a PC that wakes from sleep, and a full day of use.

**What must stay true:** idle CPU under 0.5% of one core with both on, measured when each is built. The bar is drawn again only if what it shows has changed.

### Genie effect

Built for minimizing with a window's own button, from the Dock and from the menu bar, and for coming back from the Dock. Tried on 27 December 2026 on one PC with two screens at 60 Hz. Frames and times were measured with a prototype.

- **How it works.** A picture of the window is cut into 100 slices, across the way to the Dock. Windows' compositor moves and bends them, so OpalShell draws nothing during the flight.
- **It is smooth.** Every flight had about 60 frames a second and none was dropped, also with a maximized window. A Dock at the left works the same way.
- **Windows' own animation** can be turned off for one window. The window then goes in one step, instead of moving for another 0.14 s.
- **From the Dock**, the window is gone 0.08 to 0.12 s after the click, because its picture has to be made first.
- **On its own thread**, so the Dock never waits. If a program takes over 0.3 s to give its picture, or anything else goes wrong, the window is minimized without the effect.
- **Never over the whole screen.** Windows would take that for a full-screen app, and the Dock and the menu bar would hide. The effect's window is only as large as the flight needs.
- **Pictures of minimized windows** are needed for the way back. They stay in memory, packed, up to 64 MB together, and are dropped when the window is back or closed. With the effect on, OpalShell used 41 to 66 MB of private memory in these tests, against 37 MB with it off.
- **Tried:** the Dock at the bottom, left and right, a second screen, a maximized window, Calculator and Edge with a moving page, a click in mid-flight, and quitting in mid-flight.
- **From the window's own button**, Windows says so only when the window is already going. So the picture is made when the pointer reaches the button, and waits in the effect's window, which is hidden until then. It was ready 0.06 to 0.11 s after the pointer arrived. With a faster click, Windows' own animation plays.
- **Which button it is.** Programs are asked what is under the pointer, but only near a window's top corner. Windows' own answer still follows the narrower buttons of old versions, so the place counts too. It worked with a classic window, Edge, Calculator and Terminal.
- **The pointer is followed** with events that Windows puts in a queue, so it is never held up. At 1,000 of them a second, the most a usual mouse sends, this took 1 to 5% of one core in a test program, and nothing while the pointer was still.
- **A pointer that rests** on the button for 10 s lets the picture go. When it moves there again, a new one is made.
- **From the keyboard**, there is also no warning, so the picture is made when the Windows key goes down. With Down pressed 0.06 to 0.15 s later, it was ready in all of six tries. Windows' own animation is turned off with it, because at the Down key it can be too late, and both would play. Windows tells of the Windows key, but not of the arrows it uses with it. So a window that is snapped or maximized that way also goes without an animation.
- **Hearing the keys** has a switch of its own, off by default. Windows tells a program of all keys or of none, and OpalShell otherwise promises not to watch the keyboard. The keys arrive in a queue, so typing is never held up.
- **Still open:** a try with Windows key+M and D, minimizing by touch or by the app itself, video and games, and 120 Hz and more.

### Desktop widgets

Planned on 29 December 2026. An empty card has been [tried](#the-empty-card), and the [base, the clock](#the-base-and-the-clock), the page in Settings, the [date](#the-date), the [calendar](#the-calendar), the [player](#the-player) and the [agenda](#the-agenda) are built. The rest isn't yet. The tasks are in the [roadmap](ROADMAP.md#phase-9-after-10). MacDock has over 40 kinds of widgets, stacks, a gallery and cards that expand. OpalShell takes the idea and none of the drawing code, and starts with six.

**Order of work.** The risky part comes first:

1. A prototype: one empty card that stays on the desktop. The rest waits until it passes the tries below. **Built.**
2. The base and the page in Settings, with the clock as the first card. **Built.**
3. Date, calendar and player, which show what OpalShell already knows. **Built.**
4. Agenda, then weather, which need data from outside. **Built.**
5. Measuring everything together. **Done**, see the [results](#all-six-together).

**The cards**

| Card | Shows | Sizes | On click | Data |
|---|---|---|---|---|
| Clock | A round clock with hands | Small, large | Nothing | The PC's clock |
| Date | Weekday and date, with the time in large digits | Small, medium | Nothing | `BarClock` |
| Calendar | The month, with today marked | Small, large | Other months | `CalendarMonth`, with the first day of the week from Settings |
| Agenda | The next appointments, with time and place | Medium, large | Choosing a calendar, if there is none | `.ics` files and links |
| Player | Cover, title, position and buttons | Medium | The buttons | `Media`, shared with the status island |
| Weather | Now, and the next hours and days | Small, medium, large | Choosing a place, if there is none | Open-Meteo, shared with the menu bar |

Small is 160 by 160, medium 332 by 160 and large 332 by 332, at 100%. The space between cards is 12, so two small ones are as wide as a medium one.

**On the desktop**

- **Above the icons, below every app.** Each card is a window of its own at the bottom of the pile, just above the desktop. It never comes forward or takes the keyboard on a click. Cards can cover desktop icons, so a new one goes to the first free place from the top right, and the user can move it.
- **Not inside Explorer's own window.** That would keep a card on the desktop by itself, but it relies on undocumented windows, and the cards would be lost whenever Explorer restarts.
- **Show desktop is the risk.** Windows key+D puts the desktop above all other windows, and so above the cards. MacDock looks at the order of the windows again and again to repair that. OpalShell will do it only when Windows says that another window came to the front, an event it already uses for the Dock.
- **To try with the prototype:** Windows key+D twice, the Show desktop button, a click on the desktop, a restart of Explorer, a second screen, virtual desktops, another scale, a full-screen game, and a wallpaper that changes. If Windows key+D can't be made reliable with events alone, stop and choose again before building any card.
- **Moving.** Drag a card to move it. It lines up with the other cards and the edges of the screen, and can't lie on another card. Size and **Remove** are in the right-click menu.
- **Places** are saved as the screen, its nearest corner and the distance from it, so a new resolution or scale doesn't push a card off the screen. If a screen is gone, its cards wait for it and don't move to another one.
- **Keyboard.** A shortcut, Ctrl+Alt+W at first, brings the cards in front of the windows and puts the keyboard on the first one. The arrow keys go from card to card, the menu key opens a card's menu, and Esc sends them back. Moving a card also works from its menu. Screen readers get one text for each card, such as "Weather, Paris, 8 degrees, rain".
- **Look.** The surface, corners, font and accent color of the theme, with the rules in the [design notes](../design/README.md). Today in the calendar is a filled circle in the accent color, as in the menu bar's calendar. The weather needs new symbols in `Symbols.cs`.

#### The empty card

Built and tried on 29 December 2026, on Windows 11 build 26300 with two screens at 100%. The base has since replaced it. **Windows' events are enough**, so nothing has to be checked again and again.

- **How it works:** `DesktopLayer` puts the cards directly above the desktop, wherever Windows has moved that. It needs two events. "Another window is in front" comes before Windows has finished with Show desktop, so the cards stayed behind with that one alone. "The order of the windows has changed" comes after it.
- **If another program wants the same place,** both could move their windows back forever. After 20 times in a second, `DesktopLayer` waits for another window to come to the front, or for the next second.

| Tried | Result |
|---|---|
| Windows key+D, five times on and off | Right each time. Once, the cards were above other windows for about 20 ms |
| Show desktop, asked of Explorer as its button does | Right, and the cards can be seen |
| The desktop in front, without Show desktop | Right |
| A restart of Explorer | The cards stay, and are in the right place from the start |
| A second screen | A card on each |
| Idle for 40 seconds | 0% of a core, 22 MB of private memory for the process with both cards, and no handles left behind |

**Still to try:** virtual desktops, another scale, screens that come and go, a full-screen game, a wallpaper that changes, a real mouse on a card, and a program such as Rainmeter that also keeps its windows there.

#### The base and the clock

Built and tried on 29 December 2026 on the same PC. **Desktop widgets** in the Dock's right-click menu adds and hides them, as the page in Settings does. A card's own menu has its size, options, **Add a widget**, **Hide all widgets** and **Remove**.

- **Places.** A card that is moved jumps to a line from 10 pixels away. Dropped on another card, it goes to the nearest free place. There can be 40 on all screens together.
- **Settings and profiles.** The cards are in the settings file, and profiles leave them out.
- **Can it be seen?** Only a second hand needs to know. While a window covers the clock, it stops, and OpalShell looks again when the order of windows changes, once a second at most, and every 10 seconds. While the PC is locked, clocks are drawn once a minute. A clock without a second hand is drawn once a minute anyway.

| Tried | Result |
|---|---|
| Windows key+D, three times on and off | Right each time. In three of the six changes, the cards were above other windows or behind the desktop for about 15 ms |
| Covered by a window, then Windows key+D | The second hand stands still, then moves again |
| Dragging, also to the second screen, and a restart | The cards line up and keep their place |
| Ctrl+Alt+W, Tab, Esc | The cards come to the front, a screen reader gets "Clock: 6:03 PM", and the app from before is in front again |
| 24 cards added, resized and removed | No handles or threads left behind |

| Idle for 40 seconds | Of one core | Private memory |
|---|---|---|
| Widgets off | 0% | 31 MB |
| A clock | 0% | 34 MB |
| A clock with a second hand | 0.2% | 34 MB |
| Four clocks with second hands | 0.2% | 39 MB |

These are for the Dock and the clocks alone, without the menu bar, in a build for testing. The work Windows does to put them on the screen isn't in them. **A second hand uses a good part of the 0.5%** that all of OpalShell may use, so it stays off by default.

**Not tried:** locking the PC, a real mouse, a scale other than 100%, and what is still open for the empty card. The restart of Explorer was tried only with the empty card.

#### The date

Built and tried on 29 December 2026 on the same PC. `DateFace` in `Core` has its texts, tested with every region .NET knows.

- **As in the region.** The order of day and month, 12 or 24 hours, and AM or PM below the digits. It doesn't follow the date format chosen for the menu bar, which can be anything and may have no time.
- **It always fits.** A longer time gets smaller digits, and a small card shortens the month if it has to.
- **The accent color** is on the first line, moved toward the text's color until its contrast is 4.5. Pearl's blue gets a little darker that way.
- **Drawn only when a text has changed,** so once a minute. A new region, time zone or font shows at once.

| Tried | Result |
|---|---|
| Eight regions, such as the United States, France, Korea and Bulgaria, in Opal, Pearl and Onyx | Everything fits, in both sizes |
| Drawn again 48 times | No handles or memory left behind |
| Two date cards for 145 seconds | 16 to 31 ms of work at each full minute, so about 0.05% of a core at most. 35 MB of private memory, where a clock alone took 29 |

**Not tried:** changing the font, or the region or time zone of Windows, while a card shows.

#### The calendar

Built and tried on 29 December 2026 on the same PC. It uses the same `CalendarMonth` as the menu bar's calendar.

- **Other months** come with the arrows, the wheel, Page Up and Page Down, or the card's menu, which also has **Today**. The next day, the card is back at this month, so nobody finds an old one there.
- **A small card** shows only the weeks and days of the month itself, and shortens the month's name if it has to. A large one always has six weeks, so its days stay in place.
- **The first day of the week** is the one chosen for the menu bar. Settings can only change it while the menu bar is on.
- **Drawn only when something has changed.** Each full minute, the card only compares the day, the month and the region.

| Tried | Result |
|---|---|
| Six regions, such as France, Japan and Saudi Arabia with the Islamic calendar | Everything fits, except the long Islamic title on a small card, which is cut with "…" |
| The last minute of the year | January, with the 1st marked, also while October was shown |
| 160 other months | No handles or memory left behind |
| A small and a large one, idle for 40 seconds | 0% of a core, 38 MB of private memory |

**Not tried:** a real mouse or touchpad, and a language from right to left.

#### The player

Built and tried on 29 December 2026 on the same PC.

- **One source.** `DockGroup.UseMedia` gives the status island and the cards the same `MediaStatus`. It starts with the first one that asks, and ends when the last one leaves. The cover is made in the largest size that is needed.
- **The line** shows how much has been played. A click on it goes to that place, if the player allows it. There is no line without a length, as with live radio. The times are only in the island's panel.
- **The line moves** once a second, and only if that is a whole pixel. Behind a window it is brought up to date every 10 seconds, with the same timer as the second hand of the clock.
- **Buttons** that the player doesn't offer are faint, and grey in the card's menu. The menu has them for the keyboard.
- **Nothing playing** leaves a card with a note, "Nothing is playing" and faint buttons.

| Tried, with a made-up player | Result |
|---|---|
| Three themes, three languages, long and Japanese titles, no cover, no artist, no length | Everything fits. A long title takes two lines, then ends with "…" |
| Buttons, the line and the menu | Each asks the player for the right thing, and faint buttons ask for nothing |
| Dragged by a button | The card moves, and the button isn't pressed |
| Island turned off and on, widgets turned off and on | The other one goes on. The source closes when both are off |
| A language from right to left | Cover, text and line are mirrored, and the buttons keep their order |
| 160 other tracks with covers | 4 handles and 1 MB more |
| Idle for 40 seconds with nothing playing | 0% of a core, 35 MB of private memory |
| Playing and paused, on a busier PC | 0.63% each, beside 0.51% for a copy without widgets: about 0.1% more |

With Windows' own source, only showing the title and position of a track was tried. It came without a cover.

**Not tried:** the buttons and the line with a real player, a real mouse or touchpad, and other scales than 100%.

#### The agenda

Built and tried on 29 December 2026 on the same PC. It reads calendar files, up to ten for all agendas together.

- **Reading** is in `CalendarFile`, without a library: daily to yearly repeats with their usual rules, single ones that are left out, added or moved, and time zones by the names of Windows, the internet's list or the file's own description.
- **Never a guess.** What it doesn't understand is left out, and the card says "Some appointments may be missing". That goes for repeats by the hour, by the number of the week or in other calendars, and for changes to "this and all that follow" written as one.
- **Clock changes.** An appointment from 22:00 to 06:00 ends at 06:00 in every night. One at a time that is skipped in spring shows an hour later, as the standard says.
- **`AgendaStatus`** reads on its own thread when a file changes, on a new day and in another time zone. Windows doesn't tell of changes on every drive, so it also looks at the time of the file every ten minutes.
- **Files are chosen in Settings**, which also says how many appointments it found. A file that isn't a calendar is refused.

| Tried | Result |
|---|---|
| 3,663 files with random repeats, exceptions and time zones, against the Python library `recurring-ical-events` | The same 179,000 appointments, except five at a time that is skipped in spring, which the library shows as they are |
| A file that is replaced, half written, locked by another program, deleted and put back | The card follows within about two seconds, and names a file that is gone |
| 16 MB with 16,000 appointments | Read in 0.4 s, 66 MB of private memory |
| Idle for 40 seconds with an ordinary file | 0.08% of a core, 34 MB |
| Three themes, three languages, and one from right to left | Everything fits. Long titles and places end with "…" |

**Links**, built and tried the same day:

- **`OnlineCalendar`** reads a link every 30 minutes, and at once on a new day. It asks only whether something has changed, if the service can tell. After it didn't work, it tries again after 1, 5, 15 and 30 minutes. No timer of its own: the clock of the cards does it.
- **The link is a secret.** `Secrets` has Windows encrypt it for this user, and Settings shows only the name of the service. Settings keeps a link only after it has led to a calendar.
- **Old appointments stay** while the service can't be reached. After three hours, the card says when they were read. In another time zone they are dropped until they can be read again, because a wrong time is worse than none.
- **The log says what kind of failure it was**, for links and for the weather: `WebFailure` writes, for example, `NameResolutionError, HostNotFound 11001`. It never writes the message itself, because that can name the service. Added on 30 December 2026, after four failures in a row that the log didn't explain. Their cause is still unknown.
- **Signing in to Google** instead would need a registered app that Google checks, and keys kept on the PC. The link does the same for reading.

| Tried, with a server on the same PC | Result |
|---|---|
| Not found, a fault, a web page, a loop, an insecure address, an unknown certificate, no answer | Refused, each with a reason, and the link isn't kept |
| An answer without end, and a small one that unpacks to 200 MB | Given up at 20 MB |
| Changed, unchanged, broken for a while, no longer valid | The card follows, or says what is wrong |
| A link saved by another user, simulated with a damaged one | The card and Settings say so |
| Widgets off, or the link removed | No more questions to the service |
| 12 changes between good and bad answers | No handles or memory left behind |
| Google's public calendar of holidays in the United States | Read completely, 30 days |

**Not tried:** a private link or a real export of Google, Outlook.com or iCloud, a real new day, sleep, and a network drive.

#### The weather

Built and tried on 29 December 2026 on the same PC.

- **`WeatherStatus`** belongs to `DockGroup` now and serves the menu bar and all cards. It exists while one of them shows it. When the place changes, a late answer for the old one is left out.
- **Sizes.** Small has the weather now and today's lowest and highest temperature. Medium adds the next four days. Large has five of the next hours, every second one, and four days with the chance of rain.
- **Old forecasts.** After 90 minutes without a new one, the card shows what the last one expected for this hour, and when that was made. After about a day, it says that the service can't be reached.
- **In Settings,** the part about the place is there once, and moves to the page that is open: that of the menu bar, or that of the widgets if there is a weather card.
- **The source** is a link in the card's menu.
- **Found on the way:** each time the widgets were turned off and on, four handles stayed behind, whatever the kind, and two more with the weather, because Windows' timer and its handler keep each other in memory. The base and the weather now use `PanelTimer`, which parts them.

| Tried, with a made-up service on the same PC | Result |
|---|---|
| Four themes, three languages, one from right to left, 150% | Everything fits. A long place ends with "…", and a wide temperature such as -32° gets smaller |
| Menu bar and three cards together | One request for all |
| Widgets off and the menu bar's weather off | No more requests |
| No place | No requests, and a click opens Settings |
| Another place while an answer is on its way | Only the new one shows |
| Refused, a fault, a web page instead of an answer | The last forecast stays |
| 16 times off and on, and 16 other places | No handles left behind |
| At rest for 50 seconds with three cards, in processor cycles | About 0.01% of a core. A slice of 5 seconds went up to 0.24% at the change of a minute, as with the clock. 39 MB of private memory, beside 38 MB with other cards |
| The real service, once, for Paris | Right, also with another date there |

**Not tried:** a full day of use, sleep, and a screen that really is at another scale.

#### All six together

Measured on 29 December 2026 on the same PC. **At rest, all six stay under 0.5% of one core**, also with a second hand and music.

| At rest for one minute | Of one core | Private memory |
|---|---|---|
| No widgets, no menu bar | 0.003% | 26 MB |
| All six | 0.14% | 50 MB |
| All six, with a second hand | 0.09% | 54 MB |
| All six, with a second hand and music playing | 0.17% | 53 MB |
| The menu bar, no widgets | 0.36% | 42 MB |
| The menu bar and all six | 0.13% | 60 MB |

- **Differences of about 0.2% mean nothing here.** The menu bar can't cost more without widgets than with them, and a second hand can't make them cheaper. Each number is one run of a minute, and one or two short bursts make up much of it.
- **Memory:** the six add about 24 MB without the menu bar, and 18 MB with it.
- **When windows change places** once a second, it was 0.43% without widgets or menu bar, and 0.65% with all six. Each time, OpalShell looks whether the widgets are still in their place.
- **How:** a Release build with the large sizes, or medium where there is no large one, outside the visible screen. Counted in processor cycles, in twelve slices of five seconds after a minute of warming up, and only while nobody used the PC. The music and the weather service were made up.
- **One copy with widgets at a time.** Several at once gave up to 3% and more, probably because each puts its widgets back in the same place above the desktop.

**Everything at once.** Measured on 30 December 2026 in the same way, but three times, with the two copies without widgets running beside it. **It stays under 0.5%, but one run came to 0.45%.**

| At rest for one minute | Three runs, of one core | Average | Private memory |
|---|---|---|---|
| The menu bar | 0.24%, 0.28%, 0.27% | 0.26% | 41 MB |
| The menu bar and music | 0.29%, 0.29%, 0.37% | 0.32% | 41 MB |
| The menu bar, all six, a second hand and music | 0.45%, 0.38%, 0.32% | 0.38% | 64 MB |

- The six widgets with a second hand add about 0.07%, and 23 MB.
- The busiest moments mostly came at the same time in all three copies, so they were mainly answers to something else on the PC.
- With windows changing places once a second, it was 0.92% on average, against 0.49% for the menu bar and music.
- The menu bar had its usual items, without network speed, weather and lyrics.

**When windows change places, made cheaper** on 30 December 2026. These are the parts that belong to the widgets, counted inside the program with all six, a second hand and music, while windows changed places about once a second. The whole program varies too much from minute to minute to show the difference.

| Part | Before | After |
|---|---|---|
| Are the widgets still just above the desktop? | 0.23% | 0.09% |
| Is the clock covered? | 0.07% | 0.05% |
| Together | 0.31% | 0.13% |

- Windows sends four or five notices for one change. Those that arrive together now get one answer. It isn't delayed, or the widgets would be gone for a moment with Show desktop.
- The desktop is found by its name, instead of by going through all windows.
- Whether a clock is covered is looked at once a second at most, and only windows large enough are examined. The cards are told the time again only if the answer is another one.
- **Tried:** the old and new checks gave the same answers for 683 places and 3,000 orders of made-up windows. Cards that were pushed forward went back in 3 to 18 ms, as before (2 to 21 ms). A covered clock stopped, and went on 0.1 seconds after it was free.
- **Not tried:** Windows key+D with this version.

**Not measured:** network speed, weather and lyrics in the menu bar on top of all this, a PC in use, and the work Windows does to put the widgets on the screen.

**Each card**

- **Clock and date** wake up once a minute, as the clock in the menu bar does, also when the bar is off. The second hand is off by default. With it, the card is drawn once a second. It steps instead of gliding, because a gliding hand would have the screen drawn all the time, as with the [wave](#status-island).
- **Calendar** draws only at midnight, when the clock or region changes, and when the user looks at another month.
- **Player.** One `Media` serves both the island and the card, so having both costs little more than one. It works with the island turned off. Nobody sees a card behind a window, so it doesn't follow the position then.
- **Agenda, from Windows. Left out.** Windows gave a program without a package its calendar store, although its documentation says that only packaged apps can have it. On the PC used here, there was one calendar with no appointments in it, a year back and a year ahead, with both the new and classic Outlook installed. It isn't known whether those have any. An agenda that stays empty while the user's calendar is full would be worse than none.
- **Agenda, from a file or link.** Both are [built](#the-agenda). The link serves Google Calendar, Outlook.com and iCloud, which all offer one, without signing in to any of them.
  - The link works like a password. It must use HTTPS, and it is never written to the log or put in an exported profile.
  - It is read every 30 minutes while the card is on. The answer comes from a stranger, so its size is limited and it is read as plain text.
  - Repeated appointments and time zones are the hard part, and are written in `Core` with tests. If an appointment repeats in a way OpalShell can't read, the card says that something is missing, instead of leaving it out silently.
- **Weather** comes from [Open-Meteo](https://open-meteo.com), which needs no account or key. It is off until the user adds the card or the menu bar's item, and types a place. OpalShell never asks Windows for the location.
  - **What is sent:** the place that was typed, once, to find it. After that, only its coordinates, every hour while the card or the [menu bar's weather](#network-speed-and-weather-in-the-menu-bar) is on. The service sees the IP address, and says that it keeps logs with coordinates for up to 90 days. Settings says this in plain words.
  - **[Its terms](https://open-meteo.com/en/terms)**, read on 29 December 2026: free for apps without subscriptions or advertising, with donations allowed, and the source has to be named. The card therefore shows "Open-Meteo.com" as a link in its menu and in Settings.
  - **The limit** is 10,000 requests a day "by IP addresses and application". If that means all copies of OpalShell together, at 24 a day it would be reached with about 400 users. **Ask Open-Meteo before publishing it.** If OpalShell is ever sold, it needs a paid plan or another service.
  - Without an answer, the last forecast stays with its time, and after a day the card says that there is none.

**In Settings. Built** on 29 December 2026. A page of its own: one switch for all widgets, off by default, then the kinds to add, then a list of the cards that are there, with the size and options of each and **Remove**. A new card goes on the screen where Settings is, and turns the widgets on. A card whose screen is gone is in the list too, so it can be removed. Adding is also in the right-click menu of the Dock. The settings file gets a list of cards with their kind, size, place and options. Profiles leave the cards out at first.

**In the code.** Places, sizes, repeated appointments, and reading of the forecast go in `Core`, with tests. The order of windows goes in `Platform`. The cards are in `App`, drawn like the panels.

**What must stay true**

- With widgets off, there is no window, timer, thread or connection for them. A card that is removed stops everything only it needed.
- A card that can't be seen, because a window fills its screen or the PC is locked, isn't drawn. It is brought up to date when it can be seen again.
- **Idle CPU stays under 0.5% of one core.** This is tight: the copy in daily use was already at [0.49%](#new-options-and-controls). So each card is measured when it is built, and not only at the end. If there is no room, make the island and system information cheaper first.
- Every new connection is added to the README, `SECURITY.md` and the user guide in the same change.

**Left out for now:** world clock, timer, calculator, quick actions, stacks, cards that expand, and adding or changing appointments. **Left out for good:** gold, stocks and sports, as under [What to drop](#what-to-drop).

### Updates

- **Why its own signature.** A checksum beside the setup would prove little: whoever can replace the setup on GitHub can replace the checksum too. So the maintainer signs each setup with a key that GitHub never has, and OpalShell has the public part built in.
- **What is signed** is the version, the size and the SHA-256, so an old setup with a known fault can't be offered as a new one. Addresses are made from the version number, never taken from GitHub's answer.
- **Checked and opened without a gap.** From before the check until the setup has started, nobody can write to the file.
- **The setup shows its pages**, and isn't run silently, so that changed terms are asked again.
- **What this doesn't stop:** someone who takes over the page on GitHub can hide a new version. And the maintainer signs what GitHub built, so the build has to be checked before it is signed.

### Startup

Measured on 26 December 2026 on the same PC. The time is from the start of the program to a visible Dock, the middle of five runs.

| Version | Dock only | With launcher and menu bar |
|---|---|---|
| Baseline, `f5f036d`, local build | 0.34 s | |
| Before, `8c90ed9`, local build | 0.42–0.44 s | 0.46 s |
| Before, published package | 0.51 s | Not measured |
| **Now, published package** | 0.34 s | **0.32 s** |
| MacDock 3.4.1, normal features | | 0.51 s |

- No single change slowed it. Each feature since the baseline added 10 to 20 ms, because it uses more code, and .NET compiles code when it is first used. That was about half of the start.
- **Compiled before it is shipped.** The two libraries that connect .NET to Windows' compositor come without compiled code, and `dotnet publish` leaves them so. The project now asks for it. The zip grew from 64 to 73 MB.
- **Settings and themes** are read by code made while building, instead of at every start.
- **The graphics card** is connected to on another thread, while the settings are read. This is now what the Dock waits for.
- Only the published package is compiled in advance. A local build starts more slowly, so measure the package.
- With the launcher and menu bar on, the package used 44 MB of private memory after 2 minutes, and its idle CPU settled at 0 to 0.16% of one core after the first minute.
- The first start of a new copy takes about 2 seconds, and took 2.7 before. This is probably Windows' virus scanner reading new files.

## Main risks

| Risk | Response |
|---|---|
| Taskbar stays hidden after a crash | Build and test the restore path first, including after a forced stop |
| Windows updates break undocumented behavior | Keep it all in `Platform`; let features fail without taking down the dock |
| Native AOT doesn't suit the overlay windows | Test in the prototype; treat Native AOT as optional |
| Scope grows back | New features wait until version 1 ships, except the [options and controls](#new-options-and-controls) added on 28 December 2026, and the six [desktop widgets](#desktop-widgets) and the [network speed and weather](#network-speed-and-weather-in-the-menu-bar) added on 29 December 2026 |
| Antivirus warnings | Sign releases, avoid global keyboard hooks where possible |

## Decisions made

- Name: OpalShell. Check GitHub, domains and trademarks for conflicts before publishing.
- Free and open source, MIT license.
- Windows 11 only.
- The "Drop" list stands for now.
- The Windows taskbar stays untouched until restoring it is proven reliable.
- The look is OpalShell's own, not a copy of macOS.
