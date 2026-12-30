# Changelog

Notable changes to OpalShell, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and version numbers follow [Semantic Versioning](https://semver.org/).

## Unreleased

Work toward the first release, 0.1.0. Nothing has been published yet.

### Added

- A logo: a shell in the colors of an opal. It is the icon of `OpalShell.exe` and its Settings window.
- Dock with pinned and running apps, marks for running and active apps, and magnification.
- Click to open an app, bring it to the front, minimize it or go to its next window.
- Drag to reorder and pin, and pin or unpin from the right-click menu.
- An app pinned from the Start menu keeps one icon while it runs.
- Pins follow apps that move to a new folder with each version, such as Discord, Slack and GitHub Desktop.
- Pin files, folders and web links with **Add to Dock** in the right-click menu.
- Add pins from the Windows taskbar: **Add to Dock > From the taskbar...** shows them, and you choose which to add.
- Separators, from **Add to Dock**: thin lines between your pins, as many as you like. Drag them to move them.
- Recycle Bin, from **Add to Dock**: shows whether it is empty, takes dropped files, and asks before emptying.
- Drop files on an app to open them with it, or drop apps, files, folders and web links between icons to pin them.
- A message says why when something on the Dock can't be opened.
- App names above the icon under the pointer.
- The Dock hides while a full-screen app is open, also while you use another screen.
- Position: the Dock can be at the bottom, left or right of the screen.
- Several monitors: choose which screen has the Dock, or show it on all of them. If the screen is unplugged, the Dock waits on the main one.
- Use the Dock from the keyboard: Ctrl+Alt+D goes to it, and the shortcut can be changed or turned off.
- Screen readers can read and use the Dock, and it follows Windows' contrast themes.
- The right-click menu lists an app's open windows.
- Badges: unread counts from apps that put them in their window titles, and a dot when an app asks for attention. They can be turned off.
- Hide automatically: the Dock slides away when not in use, always or only while a window overlaps it, and returns when the pointer rests at the edge of the screen. Off by default. Both delays can be set, and it can stay in sight while the desktop is in use or the launcher is open.
- Genie effect: a window minimized with its own button, from the Dock or from the menu bar bends into its Dock icon, and comes back out of it. Off by default. **Also from the keyboard** does the same for Windows key+Down, M and D.
- Hide the Windows taskbar, off by default. It comes back when OpalShell closes, crashes or is stopped by force, and `OpalShell.exe --restore-taskbar` brings it back by hand.
- App launcher: all your installed apps in one panel, opened from a Dock button (**Add to Dock > App launcher**) or a shortcut chosen in Settings. Off until you add one of them. Its icons are loaded by a second `OpalShell.exe` that runs for a few seconds, which saves about 36 MB of memory.
- Search in the launcher as you type. It forgives small typing mistakes and puts the apps you open often first.
- Right-click an app in the launcher to run it, run it as administrator, or open its file location.
- Pin from the launcher: drag an app to the Dock, or right-click it to pin or unpin it.
- Pinned apps in the launcher, in your own order. It opens with them, and **All apps** shows the rest. Folders are among the pinned apps.
- Launcher layout in Settings: the number of columns, the space between rows, and whether pinned apps show their names.
- Your picture and name, settings, user folder and a power menu at the bottom of the launcher.
- Faster start: the published Dock shows in about a third of a second, instead of half a second.
- Folders in the launcher: drag one app onto another, or right-click it and choose **Add to folder**.
- Menu bar, off by default: a thin bar at the top that other windows keep clear of. It shows the active app with its window commands, tray icons, network, sound, battery, and the date and time.
- Each menu bar item can be turned off in Settings, and those at the right can be dragged into any order, or moved with Ctrl+Left and Ctrl+Right. The bar can be on one screen or on all of them. Ctrl+Alt+B goes to it from the keyboard.
- Menu bar sizes: sliders for the size of its items, which the bar's height follows, and for the space between them.
- The menu bar can hide too: always, or only while a window overlaps it. Windows then use its space, and it returns when the pointer rests at the top of the screen.
- Keyboard shortcuts have their own page in Settings, which also lists the other keys.
- Keyboard language in the menu bar: shows the one in use. Click it for all of them, each with its layout, and choose one. It appears when you have more than one.
- Date format: the date and time in the menu bar as your region writes them, in a ready-made format, or in your own, such as `ddd D MMM, yy | hh:mm A`.
- First day of the week in the calendar: the same as Windows, Sunday, Monday or Saturday.
- Calendar: click the date and time to see the month, and to open Windows' notifications.
- Sound and brightness in the menu bar, each with OpalShell's own slider. The wheel over the icon works too, and each screen has its own brightness.
- Sound panel: the microphone, a choice of the device for sound and for calls, and a page for each device with the volume of every app.
- Bluetooth in the menu bar: turn it on or off, see the paired devices and which are connected, and pair one that is nearby.
- Status island in the middle of the menu bar: a moving wave and the title of what is playing. Click it for the cover, the position, previous, pause and next.
- Timer in the status island: set it from the calendar or a right-click on the menu bar, and see the time left in the bar. When the time is up, the island says so and Windows' alarm sound plays for up to 30 seconds.
- Notifications in the status island: a new one shows for a few seconds. Click it to read it, open its app or dismiss it. It stays quiet during Do Not Disturb, and can be turned off in Settings.
- Device alerts in the status island: a Bluetooth device connects or disconnects, the charger is plugged in or out, the battery is low, or the sound moves to another device. They can be turned off in Settings.
- More for music in the status island: shuffle, repeat and the PC's volume in the panel. Turn the wheel on the title for another track, and middle-click it to pause.
- The status island shows only its wave, at rest, once the music has been paused for a few seconds, and its parts change size and place smoothly. Windows' setting for animation effects turns the movement off.
- Lyrics in the status island and its panel, line by line as they are sung. Off at first, because they come from the internet: OpalShell sends the title, artist and length of the song to lrclib.net.
- Microphone and camera in the status island: a symbol and the name of the app, for as long as an app uses either. Click it for Windows' privacy settings. It can be turned off in Settings.
- Desktop widgets: cards on the wallpaper, behind all windows. There is a round clock, small or large, with or without a second hand, the date with the time in large digits, small or medium, a calendar for this and other months, small or large, an agenda with your next appointments from calendar files (`.ics`) or the link of an online calendar such as Google Calendar, medium or large, a player with the cover, title, position and buttons of what is playing, and the weather at a place you choose, small, medium or large. Off by default. Add one in **Settings... > Desktop widgets**, or from **Desktop widgets** in the Dock's right-click menu.
- Weather in the menu bar: a symbol and the temperature, and the next hours and days on click. Off until you choose a place in Settings, because it comes from the internet: OpalShell sends the coordinates of that place to Open-Meteo.com once an hour.
- Download and upload speed in the menu bar, as two items. Off by default.
- System information in the menu bar: processor, memory and the drive with Windows, with the details one click away. Each is an item with an icon, which can be moved or turned off by itself.
- Every menu bar item has a right-click menu with what goes with it, and can be hidden from there.
- Tray icons behind the arrow stay open after a right click, so you can use several.
- Network panel: your connections with their address to copy, switches for Wi-Fi and the mobile hotspot, and the networks nearby to connect to. Passwords go straight to Windows.
- Power in the menu bar: the charge of the battery, or a plug on a PC without one. Click it for Windows' quick settings, which are also in the network's right-click menu.
- What you drag stays visible at the pointer while it is over the Dock.
- Start with Windows, off by default.
- Three themes, Opal, Pearl and Onyx, that switch at once, and support for your own themes. Onyx is dark glass, after MacDock's main theme.
- The Dock, menu bar, launcher, panels, menus and Settings all have the colors of the theme. A theme can set them with `surface`.
- Themes can give the menu bar its own colors, and run their colors from top to bottom.
- Match Windows: the theme can follow Windows' light and dark mode.
- Matching icons for Windows' own apps, the launcher and the Recycle Bin, drawn for OpalShell. With dark themes, nine of them have a dark version.
- Icon packs: choose one under **Icons** in the right-click menu or in Settings, or use apps' own icons. **New icon pack...** makes a folder with instructions for a pack of your own.
- Choose your own icon for any app from the right-click menu, and go back to the original.
- The settings file has a backup, used by itself if the file is damaged.
- Profiles: export and import pinned apps and theme, with a backup before each import.
- Live window previews, with switching and closing. Minimized windows show their last picture. They can be turned off.
- Settings window with a sidebar: General, Appearance, Dock, Menu bar, App launcher and About. Open it from the right-click menu or by starting OpalShell again.
- An app's right-click menu on the Dock has only what is about that app. The rest is in Settings, and in the Dock's own menu: right-click between two icons or at either end.
- Accent color: from the theme, from Windows, or your own.
- Sliders for icon size, spacing, magnification and animation time, on top of any theme.
- Font: Inter, DM Sans, Windows' own, or with **Other font...** any font on your PC, for the Dock, launcher, menu bar and Settings. Inter is the default.
- Background: sliders for the transparency of the Dock and of the menu bar, and a switch for the blur behind them. Themes can turn the blur off too.
- Spanish and French, besides English. OpalShell follows Windows' language, and **Language** in the right-click menu or in Settings changes it at once.
- Your own translations: a language is one text file, and anything missing from it appears in English.
- Languages written from right to left: the Dock, launcher, menu bar and Settings are laid out the other way round.
- Updates: OpalShell asks GitHub once a day whether there is a newer version, and says so in the Dock's menu. **Settings... > About** downloads it, checks its signature and opens it. The daily question can be turned off.
- About page in Settings, with the version, and the licenses of OpalShell and of everything that comes with it.
- An installer, for the current user and without administrator rights, in English, Spanish and French. An update closes OpalShell first. Uninstalling also removes the startup entry, and asks whether to keep your settings.
- The installer asks you to accept Microsoft's terms for the few files in the package that aren't open source. An update doesn't ask again.
- `dev.ps1`, with commands to build, test, run, package and clean.
- GitHub checks every change by building, testing and packaging it. A version tag prepares a draft release with a checksum.
- User guide, with screenshots: installing, everyday use, customizing and common problems.
- Roadmap, contributing guide, security policy, translation guide and icon pack guide.

### Changed

- One mark for what is in use, the same everywhere: a short line of light, in the colors of the theme. It is below the open item of the menu bar and the active app on the Dock, and on what is selected in the launcher and in Settings. Themes can set its colors with `glint`.
- The menu bar is easier to read. Tray icons, system information, controls and the clock stand apart, the time and the name of the active app are heavier, and an open item looks different from one under the pointer.
- New symbols, drawn for OpalShell, in the menu bar, its panels and menus, and the launcher: soft lines that stay sharp at every size. The battery shows its charge in steps of 10%, also while charging, and the waves of the volume and Wi-Fi symbols light up one by one.
- The Opal theme is calmer, with its colors in the mark instead of across every surface. The menu bar of Onyx is a little less transparent, so that the date stays readable over a white wallpaper.
- Icons on the Dock are 40 pixels in every theme, a little smaller than before. A size of your own stays as it is.

### Fixed

- OpalShell crashed when a second menu was asked for while one was open, for example by a right-click at the same moment. The first menu now stays open.
- A long app name in the menu bar was cut in the middle of a letter. It now ends with "…".
- With some accent colors, the wave of the music and the keyboard's mark could hardly be seen on the menu bar.
- Apps' own icons had rough, bright edges, and some were small or off center. They are now smooth, centered and the same size.
- The title of the Settings window could be above the edge of a screen that is lower than the main one.
- At display scales such as 125%, some Dock icons and the separator were between two pixels, which made them less sharp.

### Security

- An update is opened only if it carries the signature of OpalShell's maintainer, made with a key that is not on GitHub. An older version can't be passed off as a new one.
- The question before importing a profile shows web links and left-out pins exactly as they are. A link made for it could hide the links after it, or add lines that looked like OpalShell's own.
- Theme and language files over 1 MB are refused, as those of icon packs already were. A huge one could fill the memory.
- A damaged picture, or a GIF with a very large number of frames, no longer causes an unexpected error or a long wait.
- Windows' own libraries are loaded only from Windows' folder, not from beside `OpalShell.exe`.
- Imported profiles can pin only Store apps, programs and folders on local drives, and web links, which are listed before you accept. Other files are left out, because they could be scripts. Network paths are refused, because even loading an icon from one could expose your Windows sign-in.
