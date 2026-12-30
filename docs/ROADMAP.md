# OpalShell roadmap

What is done, what comes next, and how we know a phase is finished. The reasons behind it are in the [plan](PLAN.md); finished work is also in the [changelog](../CHANGELOG.md).

**How to use this file**

- `[x]` is done, `[ ]` is not. Tick a task in the same change that finishes it.
- A task is done when it works on a real Windows 11 PC, not only when the code is written.
- Phases are in order, but a small task may be done early. **Next up** marks what to do first.

| Phase | Goal | Status |
|---|---|---|
| [1. Foundation](#phase-1-foundation) | A project anyone can build and contribute to | Nearly done |
| [2. Dock prototype](#phase-2-dock-prototype) | A fast, reliable Dock, and a decision to continue | Built; daily use and decision open |
| [3. Look and settings](#phase-3-look-and-settings) | OpalShell's own look, easy to change | New option open |
| [4. Languages](#phase-4-languages) | OpalShell in your language | Built; fluent speakers to check it |
| [5. A complete Dock](#phase-5-a-complete-dock) | Everything people expect from a dock | In progress |
| [6. App launcher](#phase-6-app-launcher) | Find and open any app | Nearly done |
| [7. Menu bar](#phase-7-menu-bar) | Clock, status and tray icons at the top | Built; tries on real devices and a question about the weather open |
| [8. Version 1.0](#phase-8-version-10) | A signed release anyone can install | In progress |
| [9. After 1.0](#phase-9-after-10) | Larger ideas, chosen one at a time | Status island done; desktop widgets started, with the clock, the date, the calendar, the agenda and the player |

**Next up:** finish the open tasks in phase 2. Meanwhile, build the [new options and controls](PLAN.md#new-options-and-controls), in the order the plan gives. Then sign the program (phase 8). The [desktop widgets](#phase-9-after-10) go on alongside: the base, the page in Settings, the clock, the date, the calendar, the agenda, the player and the weather are built and [measured together](PLAN.md#all-six-together). What is left is trying them in more places, and a real private calendar link.

## Phase 1: Foundation

**Done when:** a clean copy builds and passes its tests on GitHub.

- [x] **Create the project.** A new repository with separate projects for the core logic, the Windows calls, the app and the tests, so each part can be understood and tested alone.
- [x] **Settle the license.** MIT, with MacDock credited in `THIRD-PARTY-NOTICES.md` for the code adapted from it.
- [x] **Write the plan.** Goals, scope, what is reused from MacDock and what is left out.
- [x] **Set up automatic checks.** GitHub builds the project and runs the tests on every push to `main` and every pull request.
- [x] **Add developer commands.** `dev.ps1` builds, tests, runs, packages and cleans from one place.
- [x] **Write the project documents.** Changelog, security policy, contributing guide, translation guide and this roadmap.
- [x] **Confirm the checks pass on GitHub.** The run for `74ea465` built, tested and packaged everything on 27 December 2026.
- [ ] **Turn on private vulnerability reporting.** In the repository's settings, so the instructions in `SECURITY.md` work.
- [ ] **Check that the name is free.** Look for other products called OpalShell on GitHub, in domain names and in trademark registers, before publicizing it.

## Phase 2: Dock prototype

**Done when:** the Dock has been used daily for a week without a crash, it beats MacDock's measurements, and the decision to continue is written down.

- [x] **Show pinned and running apps.** Pinned apps first, then other running apps after a separator, with marks for running and active ones.
- [x] **Open and switch apps by clicking.** One click opens an app, brings it forward, minimizes it or goes to its next window.
- [x] **Magnify icons under the pointer.** Windows' compositor runs the animation, so the app does very little work.
- [x] **Hide for full-screen apps.** The Dock leaves the screen to games and videos, then comes back.
- [x] **Reorder, pin and unpin.** Drag to reorder, drag across the separator to pin, or use the right-click menu. Separators of your own can go between pins.
- [x] **Show app names.** A label appears above the icon under the pointer.
- [x] **Start with Windows.** Off by default, and it respects the switch in Task Manager.
- [x] **Compare with MacDock.** All four targets met; the results are in the [plan](PLAN.md#baseline).
- [ ] **Use it every day for a week.** Write down every crash, glitch and missing feature. **Next up.**
- [ ] **Test starting at sign-in.** Turn on Start with Windows, sign out and back in, and check that the Dock appears.
- [ ] **Measure startup after a restart.** The current numbers were taken with the program already in memory.
- [ ] **Test other display scales.** Check sharpness, size and clicking at 125%, 150% and 200%. A test copy told to use these scales looked right and took clicks in the right places, after its Dock icons were moved to whole pixels. Tick this when Windows itself has been set to each scale, also while OpalShell runs, and Settings and the menu bar's hints have been checked.
- [ ] **Decide whether to continue.** Write down the choice (continue, change approach or stop) and the reasons in the plan.

## Phase 3: Look and settings

**Done when:** OpalShell has its own icon, app icons follow the light or dark look, and every setting can be changed without editing a file.

- [x] **Switch themes live.** Opal (dark) and Pearl (light), from the right-click menu.
- [x] **Support your own themes.** Theme files in the user's folder appear in the menu. They hold only sizes, colors and timing, never code.
- [x] **Export and import profiles.** Pinned apps and theme in one file, with a backup before each import and unsafe paths left out.
- [x] **Add the app icon.** One logo for `OpalShell.exe`, its Settings window and the README: a shell in the colors of an opal, in `logo/`.
- [x] **Show the icon set in the Dock.** Match each image to its app, prefer a light or dark version that suits the theme, and use the app's normal icon when there is no match. `icons/names.json` lists the names of each app.
- [x] **Clear the icon set for publishing.** The images used so far could not be shared, so 14 new ones were drawn for Windows' own apps, the launcher and the Recycle Bin. Apps of other companies show their own icons. [`icons/README.md`](../icons/README.md) records the sources.
- [x] **Add icon packs.** Switch between packs, and make your own from a folder of images. The [guide](ICON-PACKS.md) explains how.
- [x] **Add light and dark versions.** Nine of OpalShell's icons have a dark version, used with dark themes. The other five suit both.
- [x] **Follow Windows' light and dark mode.** An optional setting that changes theme when Windows does, using the last light and last dark theme chosen.
- [x] **Choose an icon for one app.** Use any image for a single Dock item, and be able to go back to the original. OpalShell keeps its own copy of the image.
- [x] **Build the Settings window.** Theme, Match Windows, icons, previews and startup in one place. The Dock shows each change at once.
- [x] **Add sizes and motion to Settings.** Sliders for icon size, spacing, magnification and animation time, showing changes while you drag. They apply on top of any theme.
- [x] **Choose the font and the background.** Inter, DM Sans, Windows' own font or any other on the PC. Sliders for the transparency of the Dock and the menu bar, and a switch for the blur.
- [x] **Sharpen apps' own icons.** Smooth edges, centered and equal in size, on the Dock and in the launcher.
- [x] **Arrange Settings in pages.** A sidebar with General, Appearance, Dock, Menu bar and App launcher, and pictures of the themes. Everything in the right-click menu can also be done there, so an app's own menu is short.
- [x] **Add the Onyx theme.** Dark glass for the Dock and the menu bar, after MacDock's main theme.
- [x] **Back up the settings file.** Keep the last good copy and restore it if the file is damaged. The damaged file is kept aside.
- [x] **Choose the accent color.** From the theme, from Windows, or your own. It marks the active app, sliders, switches and what is selected.

## Phase 4: Languages

**Done when:** all of OpalShell's own text appears in a second language, and someone can add another without writing code. The design is in the [translation guide](TRANSLATING.md).

- [x] **Write the translation guide.** `TRANSLATING.md` explains the planned file format and the rules for good translations.
- [x] **Move all text into one file.** Every menu, message and label has a name, and its English text is in `languages/en.json`. Tests fail on visible text in menus or Settings, and on names that are missing or no longer used.
- [x] **Load language files.** The chosen language is used, with English for any missing text. Language files hold only text, never code.
- [x] **Choose the language.** It follows Windows by default, with a choice in the menu and in Settings that applies at once.
- [ ] **Add the first translation.** Spanish and French are complete. Tick this when a fluent speaker has read one of them through.
- [x] **Check translations automatically.** Tests fail on unknown names, missing placeholders such as `{0}`, invalid files, and keyboard letters that are used twice.
- [x] **Make room for longer text.** Tried with a test language about 40% longer than English. Buttons and columns now grow with their text, and long labels in Settings continue on the next line.
- [ ] **Support right-to-left languages.** The Dock, launcher, menu bar, calendar, previews, menus and Settings start at the right. Tried with a partly translated Arabic test file. Tick this when someone who reads Arabic or Hebrew has used it.

## Phase 5: A complete Dock

**Done when:** the Dock can replace the taskbar for everyday work, and each optional part uses no resources when it is off.

- [x] **Preview windows.** Rest on a running app to see its windows live, and minimized ones as they were last, then switch to one or close it. It can be turned off.
- [x] **Keep pins working after app updates.** Some apps move to a new folder with each version, which breaks their pin. The Dock finds the new version and repairs the pin, and keeps an icon chosen for the app.
- [x] **Join a Start menu pin with its running app.** A desktop app pinned by its Start menu ID, such as `shell:AppsFolder\Microsoft.VisualStudioCode`, keeps one icon while it runs. Start menu entries that pass arguments to a shared program, such as the developer prompts, stay separate.
- [x] **Pin files and folders.** Keep documents, folders and web links on the Dock, not only apps, with **Add to Dock** in the right-click menu.
- [x] **Drag files onto the Dock.** Drop files on an app to open them there. Drop apps, files, folders or web links between icons to pin them.
- [x] **Add the Recycle Bin.** Shows whether it is empty, opens it, accepts dropped files, and asks before emptying. It is under **Add to Dock** in the right-click menu.
- [x] **Hide automatically.** Slide away when not in use and return when the pointer rests at the edge. Off by default, in the right-click menu and Settings.
- [x] **Choose the position.** Bottom, left or right of the screen, with **Position** in the right-click menu or in Settings.
- [x] **Support several monitors.** Choose which screen has the Dock, or show it on all of them, with **Screen** in the right-click menu or in Settings. It is on the main screen unless changed.
- [x] **Show badges.** Unread counts from apps that put them in their window titles, and a dot when an app asks for attention. Windows doesn't let other programs see the badges apps draw on the taskbar. Progress could only be followed by reading the taskbar again and again, so it is left out.
- [x] **Work without a mouse.** Reach and use the Dock from the keyboard and with a screen reader, and stay readable in high contrast. The shortcut is Ctrl+Alt+D and can be changed in Settings.
- [x] **Hide the Windows taskbar, optionally.** Off by default, in the right-click menu and Settings. A small second process brings the taskbar back if the Dock crashes or is stopped by force, and `OpalShell.exe --restore-taskbar` does it by hand.
- [x] **Hide when a window overlaps.** Never, when a window overlaps the Dock, or always, instead of only on and off.
- [x] **Choose the delays.** How long before a hidden Dock shows, 100 ms at first, and before it hides again, 800 ms at first.
- [x] **Show it when it is wanted.** Two switches: show a hidden Dock while the desktop is in use, and while the launcher is open.
- [x] **Add pins from the Windows taskbar.** Show what is pinned there and choose what to add. Windows has no supported way to read this, so some apps may be missing.

## Phase 6: App launcher

**Done when:** any installed app can be opened from the keyboard in a few key presses, and the launcher uses no resources when it is off.

- [x] **List installed apps.** Desktop and Store apps with names and icons, kept up to date as apps are installed and removed. Manuals, websites and uninstallers are left out.
- [x] **Open with a shortcut or a Dock button.** The button is under **Add to Dock** in the right-click menu, and the shortcut is set in Settings, using Windows' own registration rather than watching the keyboard. The launcher is off, and loads nothing, until one of them is chosen.
- [x] **Search as you type.** Forgives small typing mistakes and puts frequently used apps first. Also finds apps by initials ("vsc") and program name ("regedit"). Searches stay on the PC.
- [x] **Show a grid of apps.** Scroll with the wheel, move with the arrow keys, using the current theme. Screen readers can use it too.
- [x] **Pin from the launcher.** Drag an app to the Dock, or right-click it to pin or unpin it. An app that was pinned another way, such as from its program file, is recognized.
- [x] **Run as administrator and open the file location.** In an app's right-click menu, when Windows offers them for that app.
- [ ] **Try Run as administrator.** Accept and refuse Windows' question, for a desktop app and a Store app such as Terminal.
- [x] **Group apps in folders.** Drag one app onto another to make a folder, then name it, or use **Add to folder** in the right-click menu. Search still finds the apps in them.
- [x] **Pin apps in the launcher.** It opens with the user's own apps and folders, in any order, and a button at the top right shows all apps. These pins are separate from the Dock's.
- [x] **Choose the layout.** The number of columns, the space between rows, and whether pinned apps show their names, in Settings.
- [x] **Add account and power shortcuts.** The user's picture and name, OpalShell's settings, the user folder, and a power menu that offers only what the PC supports.
- [ ] **Try every power choice.** Lock, sign out, sleep, hibernate, restart and shut down, each on a real PC, and sleep also on a laptop with modern standby.
- [x] **Measure it.** It opens in under 0.2 seconds and leaves the idle CPU target unchanged. Memory with 167 apps fell from 67 to about 31 MB, by loading the icons in a second process that ends when it is done. The results are in the [plan](PLAN.md#app-launcher).

## Phase 7: Menu bar

**Done when:** the bar shows the right information all day with idle CPU still under 0.5% of one core, and turning it off gives back its space and resources.

- [x] **Add the bar.** A thin bar at the top that reserves its space, follows the theme and hides for full-screen apps. Off by default, on the main screen or on all of them, and usable from the keyboard with Ctrl+Alt+B.
- [x] **Show the clock and calendar.** Date and time in the user's regional format, with a small calendar on click. The calendar has a button for Windows' notifications.
- [x] **Show the active app.** Its name and icon, with commands to maximize, minimize, move and close its window.
- [x] **Show status icons.** Network, sound and battery, updated by Windows events rather than by checking repeatedly.
- [x] **Add sound and brightness sliders.** OpalShell's own, by pointer, wheel and keyboard. Brightness works for each screen that lets programs change it.
- [x] **Add Bluetooth and system information.** Turn Bluetooth on or off and see what is connected. Processor, memory and the Windows drive, read every five seconds, or every second while their panel is open.
- [x] **Give every item its own menu.** Right-click for what goes with it. All menus follow the theme, like the panels, launcher and Settings.
- [ ] **Try the battery, Wi-Fi and brightness on a laptop.** The PC used so far has no battery or screen of its own, and a cable.
- [x] **Show tray icons.** The icons other programs put beside the Windows clock, with the ones Windows hides behind an arrow. This depends on undocumented Windows behavior, so it has a thread of its own and can fail without affecting the rest.
- [x] **Switch the keyboard language.** Shows the one in use and changes it with a click. Windows has no event for a change, so the bar looks again when the windows it already watches change, and once a minute.
- [x] **Choose what appears.** Turn each item on or off in Settings, and drag those at the right to change their order.
- [x] **Measure everything again.** Repeat the MacDock comparison with the Dock, launcher and menu bar on. Memory, idle CPU and smoothness met their targets, and startup did after the next task. The results are in the [plan](PLAN.md#menu-bar).
- [x] **Start faster.** The published Dock shows after 0.32 s, 37% before MacDock's, with the launcher and menu bar on. The target was 30%. What slowed it is in the [plan](PLAN.md#startup).
- [x] **Choose the date format.** The region's own, a ready-made one, or your own, such as `ddd D MMM, yy | hh:mm A`, with the result shown while you type.
- [x] **Choose the first day of the week.** Same as Windows, Sunday, Monday or Saturday, for the calendar.
- [x] **Choose the bar's sizes.** Sliders for the size of its items, which the bar's height follows, and for the space between them.
- [x] **Hide the bar.** Never (the default), when a window overlaps it, or always. While it can hide, it reserves no space.
- [x] **Make the parts for larger panels.** Sections, pages with a way back, lists that scroll, and one switch for all panels.
- [x] **Larger sound panel.** The microphone, a choice of output and input device for music and for calls, and a page for each device with the volume of every app.
- [x] **Keyboard panel.** Each language with the name of its layout, the one in use marked, and a link to Windows' settings.
- [x] **Keyboard shortcuts in Settings.** One page for the shortcuts of the Dock, the menu bar and the launcher, with a list of the other keys.
- [x] **Larger Bluetooth panel.** Paired devices with their kind and whether they are connected, devices nearby while the panel is open, and pairing.
- [ ] **Pair real devices.** Headphones, a phone that shows a code, and a keyboard that wants one typed. Headphones paired and connected on 28 December 2026, without a code. A phone failed the first time, which led to a fix that still has to be tried. A code typed on a keyboard was only tried with pretend answers so far.
- [x] **Network panel.** Adapters with their address and a button to copy it, a Wi-Fi switch, and the networks nearby to connect to. Windows shows those only if desktop apps may use the location; the panel explains that.
- [ ] **Connect to real networks.** One with a password, a wrong password, an open one, and the switch. So far, these were only tried with pretend answers.
- [x] **Mobile hotspot in the network panel.** Turn it on or off, and see its name and how many devices use it. Windows lets OpalShell do that.
- [x] **Measure the new parts.** Idle CPU still under 0.5% of one core with every option on, and nothing left running when a panel closes. Both are met, the first with a small margin: see the [plan](PLAN.md#new-options-and-controls).
- [x] **Show the network speed.** Down and up, off by default, with details in the panel of the system information. It is read together with the rest, so it needs no timer of its own. See the [plan](PLAN.md#network-speed-and-weather-in-the-menu-bar).
- [x] **Separate the system information.** Processor, memory, drive, download and upload are items of their own, with each number right after its symbol.
- [x] **Show the power on every PC.** The charge of the battery, or a plug if there is none.
- [x] **Show the weather.** A symbol and the temperature beside the system information, with the next hours and days on click. For a place the user types. It needs the network, so it is off by default, and Settings says which service is asked and what it is sent.
- [ ] **Ask Open-Meteo about its daily limit.** 10,000 requests a day, maybe for all users of OpalShell together, which would be enough for about 400. This has to be clear before a version with the weather is published.
- [ ] **Use it for a full day.** Then check that what it shows is still right and that idle CPU is still low.

## Phase 8: Version 1.0

**Done when:** a signed OpalShell installs, updates and uninstalls cleanly on a PC that has never had it.

- [x] **Write the installer.** Installs for the current user without administrator rights, and uses the icon in `logo/`. An update closes OpalShell first. Uninstalling removes the startup entry and asks whether to keep settings. `.\dev.ps1 publish -TestData` makes one to try, apart from the real OpalShell.
- [ ] **Sign the program.** So Windows can show who published it. Look for signing services that are free for open source.
- [x] **Build releases on GitHub.** From a version tag, with a checksum, so every download can be traced to its source code. Pushing a tag such as `v0.1.0` makes a draft release, which stays private until it is published.
- [x] **Offer updates.** Asks GitHub once a day, which can be turned off. A download is opened only if it has the maintainer's own signature, which the [security policy](../SECURITY.md) explains. Before the first release, the maintainer still has to make the key with `.\dev.ps1 sign-key`.
- [x] **Show third-party licenses in the app.** An About page with the version, license and credits. The package now also has the licenses of .NET, which comes with it, and the installer asks you to accept Microsoft's terms for the files that aren't open source.
- [x] **Check the terms for the Windows SDK library.** `Microsoft.Windows.SDK.NET.dll` is under Microsoft's own terms, not an open-source license. They allow sharing it as part of a program, but only unmodified, so it is no longer compiled ahead of time, and publishing stops if it differs from Microsoft's file. Starting takes about 0.04 seconds longer. The full terms are in the package.
- [x] **Review security.** Settings, themes, profiles, icon packs, pictures and language files from strangers, messages from other programs, and the installer. Tried with thousands of damaged files and some made to deceive; the [changelog](../CHANGELOG.md) lists what was fixed. The updater was reviewed when it was written, and tried with missing, old and changed files.
- [ ] **Genie effect.** A minimized window bends into its Dock icon, and comes back out of it. Off by default. Works from a window's own button, the Dock, the menu bar and, with a switch of its own, the keyboard, with the Dock on any side and on several screens: see the [plan](PLAN.md#genie-effect). Still to do: a try with Windows key+M and D, video, games and 120 Hz.
- [ ] **Test on other PCs.** Different graphics cards, supported Windows 11 versions, several monitors and laptops with batteries.
- [x] **Write the user guide.** The [guide](USER-GUIDE.md) covers installing, everyday use, customizing and common problems, with screenshots.
- [ ] **Publish 1.0.** Release notes, screenshots and a tidy issue list. With the first download, take the note that nothing is published yet out of the user guide.

## Phase 9: After 1.0

Ideas, not promises. Each needs its own small plan before work starts.

- [x] **Status island.** A small area in the middle of the menu bar. The steps, and what is left out, are in the [plan](PLAN.md#status-island).
  - [x] **Music.** The title of what is playing, with the cover, the position and the player's buttons on click.
  - [x] **Timer.** Set one from the calendar or the right-click menu, and see the time left in the bar.
  - [x] **Notifications.** Show new ones for a moment.
  - [x] **Device alerts.** Bluetooth devices, the charger, a low battery and the sound output.
  - [x] **Microphone and camera.** Show while an app uses them, and which one.
  - [x] **More for music.** Shuffle, repeat and volume in the panel. Scroll on the island to change track, middle-click to pause.
  - [x] **Compact and animated.** Only the wave at rest while nothing plays, and smooth changes of size.
  - [x] **Wave.** Moves beside the title while music plays, in place of a small cover.
  - [x] **Lyrics.** They need the network, so they are off by default.
- [ ] **Quick controls.** Sound, brightness, Wi-Fi and Bluetooth in one panel. In the menu bar, each has or will have its own (phase 7).
- [ ] **Window overview.** See and arrange all open windows at once.
- [ ] **Touchpad gestures.** Open the launcher or overview with a swipe.
- [ ] **Desktop widgets.** Cards on the wallpaper, behind all windows. Off by default, and nothing runs while they are off. Built in this order:
  - [x] **Write the plan.** How the cards stay on the desktop, their sizes, where the agenda and the weather come from, and what is left out: see the [plan](PLAN.md#desktop-widgets).
  - [x] **Try one empty card.** It stays above the desktop and below every app, also after Windows key+D and a restart of Explorer, with Windows' events only. See the [results](PLAN.md#the-empty-card).
  - [ ] **Try it in more places.** Virtual desktops, another scale, screens that come and go, a full-screen game, a changing wallpaper, and beside another program with windows on the desktop.
  - [x] **Make the base.** Add, move, resize and remove cards, which line up with each other and keep their place after a restart or a change of screens. They follow the theme and accent color, work with the keyboard and screen readers, and stop drawing while they can't be seen.
  - [x] **Add them to Settings.** A page to turn widgets on and choose which to show, also from the right-click menu.
  - [x] **Clock.** A round clock with hands. It draws once a minute, or once a second with the second hand, which is off by default.
  - [x] **Date.** The weekday and date with the time in large digits, in the region's format.
  - [x] **Calendar.** The month with today marked, using the first day of the week chosen for the menu bar.
  - [x] **Agenda.** The next appointments, with their time and place, from calendar files (`.ics`), with those that repeat and in any time zone. Windows' own calendars were [empty](PLAN.md#the-agenda) on the PC used here, so they are left out.
  - [x] **Google Calendar and other links.** Appointments that keep themselves up to date, through the secret link that Google, Outlook.com and iCloud give for a calendar. It needs no account in OpalShell, is saved encrypted, and is off until the user adds one.
  - [ ] **Try a real private link** of Google, Outlook.com and iCloud. Only a public calendar of Google was tried.
  - [x] **Player.** The cover, title, position and buttons of what is playing, from the same source as the status island, and a quiet card when nothing is.
  - [x] **Weather.** Now, and the next hours and days in the larger sizes, with the same place and forecast as the menu bar's weather (phase 7), so both together ask once an hour. It shows nothing until the user has chosen a place.
  - [x] **Measure them.** With all six on, idle CPU is under 0.5% of one core, and they add about 24 MB of memory. See the [results](PLAN.md#all-six-together).
- [ ] **Theme and profile sharing.** An easy way to find and share them.

Features that are deliberately left out are listed under [What to drop](PLAN.md#what-to-drop).
