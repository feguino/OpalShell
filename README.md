<img src="logo/opalshell.svg" width="96" alt="">

# OpalShell

A fast, customizable dock for Windows 11. Free and open source.

**Status:** early prototype. It works, but expect rough edges and missing features.

![The Dock, with the pointer on Terminal](docs/images/dock.png)

New to OpalShell? Start with the [user guide](docs/USER-GUIDE.md): installing, everyday use, customizing and common problems.

## What works
- Pinned apps, plus any other running apps after a separator
- Dots under running apps, and a wider mark under the active one
- Click to open an app, bring it to the front, minimize it, or go to its next window
- Magnification drawn by the Windows compositor
- Hides while a full-screen app is open
- **Position**, in the right-click menu, puts the Dock at the bottom, left or right of the screen
- **Screen**, in the right-click menu when more than one is connected, chooses which screen has the Dock, or puts one on every screen
- **Hide automatically**, in the right-click menu, slides the Dock away when you are not using it: always, or only when a window overlaps it. Rest the pointer at the edge of the screen, or just beside the taskbar if it is on that edge, to bring it back. Settings has the delays before it shows and hides, and can keep it in sight while you use the desktop or have the app launcher open
- **Genie effect**, in Settings, bends a window into its Dock icon when you minimize it with the mouse or, if you turn that on too, the keyboard, and back out of it when you click the icon (off by default)
- **Hide the Windows taskbar**, in the right-click menu, leaves the Dock on its own (off by default). See [below](#the-windows-taskbar)
- Drag to reorder. Drag a running app across the separator to pin it
- Right-click between two icons and choose **Add to Dock > Separator** for a line of your own there
- Right-click an app to pin or unpin it, choose its icon, or go to one of its windows. For the options of the Dock itself, right-click between two icons or at either end, or open **Settings...**. Below, "the right-click menu" means that one
- Press **Ctrl+Alt+D** to use the Dock from the keyboard: arrow keys or a letter to choose, Enter to open, the menu key for its menu, Ctrl+arrow to move a pin, Esc to go back. Change the shortcut in Settings
- Works with screen readers and with Windows' contrast themes
- In English, Spanish and French. It follows Windows' language, or choose one under **Language** in the right-click menu. The translations have not been checked by a fluent speaker yet
- **Start with Windows**, in the right-click menu (off by default)
- Badges show unread counts from apps that put them in their window titles, such as "(3) Discord", and a dot when an app asks for attention. Turn them off with **Badges** in the right-click menu
- Rest the pointer on a running app to see its windows live, and minimized ones as they were last. Click one to go to it, or its cross to close it. Turn this off with **Window previews** in the right-click menu
- **Add to Dock** in the right-click menu pins a file, a folder, or a web link you have copied. **From the taskbar...** shows what is pinned to the Windows taskbar, to choose what to add
- **Add to Dock > Recycle Bin** shows whether the bin is empty. Click to open it, drop files on it to move them there, or right-click to empty it (Windows asks before emptying)
- Drop files on the middle of an app's icon to open them with it. Drop apps, files, folders or web links between icons to pin them there
- **Add to Dock > App launcher** adds a button that opens the launcher, with the apps you have pinned there and **All apps** at the top right. Or set a shortcut for it in Settings. Type to search: small typing mistakes are forgiven, initials work ("vsc" for Visual Studio Code), and apps you open often come first. Arrow keys and Enter, or a click, open one. Drag an app to the Dock to pin it, or right-click it to pin or unpin it, run it as administrator, or open its file location
- The launcher has its own pins: right-click an app and choose **Pin to launcher**. Drag them into any order, or use Ctrl+Left and Ctrl+Right. Until something is pinned, it opens with all apps
- Set the launcher's columns (4 to 12) and the space between its rows in Settings, and hide the names of pinned apps. The name of the selected one then shows at the bottom
- At the bottom of the launcher: your account, OpalShell's settings, your user folder, and a menu to lock, sign out, sleep, hibernate, restart or shut down. Tab goes there from the apps
- Group pinned apps in folders in the launcher: drag one app onto the middle of another, or right-click it and choose **Add to folder**, then type a name. Click the name of an open folder, or press F2, to change it. Right-click an app to take it out, or a folder to ungroup it
- Pins keep working when an update moves an app to a new version folder
- App names above the icon under the pointer
- Three themes: Opal (dark), Pearl (light) and Onyx (dark glass, after MacDock's main theme). The Dock, menu bar, launcher, menus and Settings all follow it. Choose one in Settings, or with **Theme** in the right-click menu, to switch at once
- **Theme > Match Windows** follows Windows' light and dark mode, using the last light and last dark theme you chose
- Matching icons for Windows' own apps, the launcher and the Recycle Bin, with dark versions for dark themes. **Icons** in the right-click menu or in Settings switches to another icon pack, or to apps' own icons
- Make your own icon pack with **Icons > New icon pack...**: a folder of images, no code. The [guide](docs/ICON-PACKS.md) explains how
- **Settings...** in either menu opens a window with all these options in pages, plus sliders for icon size, spacing, magnification and animation time. Starting OpalShell again opens it too
- Choose the accent color under **Appearance** in Settings: from the theme, from Windows, or your own
- Choose the font: Inter, DM Sans, Windows' own, or any other on your PC with **Other font...**. Make the background of the Dock and the menu bar more or less transparent, with or without blur. Both are under **Appearance** in Settings
- Export your pinned apps and theme as a profile, and import one

## The menu bar

Off by default. Right-click the Dock and choose **Menu bar**, or turn it on in Settings. It takes a thin strip at the top of the screen, which other windows keep clear of, and hides while a full-screen app is open. With **Hide automatically** in Settings it also slides away while you are not using it, always or only when a window overlaps it, and windows can use its space.

- **Active app:** click its name to maximize, minimize or close its window, or move it to the next screen
- **Status island:** in the middle, a moving wave and the title of what is playing in a music app or a browser. Click it for the position, the volume and the player's buttons, with shuffle and repeat if the player has them. Turn the wheel on it for another track, or middle-click to pause. It can show the lyrics line by line, which is off until you turn it on. It shows only while a player is open. A timer has its place there too: set it from the calendar, and see the time left in the bar. New notifications show there for a few seconds, and so do devices that connect or disconnect, the charger, a low battery and a change of sound output. While an app uses the microphone or camera, the island shows which one
- **Tray icons:** the icons other programs put beside the Windows clock. The ones Windows hides are behind the arrow. Windows' own settings decide which are which: right-click the arrow to choose
- **Keyboard language:** shows the one you are typing in, such as EN. Click it to see each language with its layout, and to change it. It appears when you have added more than one to Windows, and can't change it for a program that runs as administrator
- **System information:** how busy the processor is, how full the memory and the system drive are, and the download and upload speed. Each is an item of its own that you can move or turn off. The two speeds are off until you turn them on in Settings. Click one for all the details
- **Weather:** the temperature at a place you choose in Settings. Click it for the next hours and days. Off until you choose a place, because it comes from the internet
- **Bluetooth:** click to turn it on or off, to see your devices, and to pair one that is nearby
- **Sound and brightness:** click for a slider. The sound panel also has the microphone, the devices to choose from, and the volume of every app. Turning the wheel over an icon works too. Each screen has its own brightness. A separate screen needs DDC/CI, which is sometimes turned off in the screen's own menu; one that doesn't have it isn't listed
- **Network:** click to see your connections and copy their address, to turn Wi-Fi or the mobile hotspot on or off, and to connect to a network nearby. Windows shows those only if desktop apps may use your location
- **Power:** the charge of the battery, or a plug on a PC without one. Click for Windows' quick settings
- **Date and time:** written as in your region, or in a format you choose in Settings. Click for a calendar, whose weeks can start on another day, with a button for notifications
- Make its items larger or smaller, and choose the space between them, with two sliders in Settings. The bar's height follows the size of the items
- Right-click an item for what goes with it, such as mute, Task Manager or its page in Windows' settings, or to hide it from the bar
- Drag the items at the right to change their order. In Settings, turn items off, and choose the main screen, another one, or all of them
- Press **Ctrl+Alt+B** to use it from the keyboard: arrow keys to choose, Enter to open, the menu key for its menu, Ctrl+Left or Ctrl+Right to move an item, Esc to go back

Tray icons depend on Windows behavior that Microsoft doesn't document, so a Windows update may stop them. The rest of the bar, and the taskbar's own icons, don't depend on it. An icon that changes while Windows' Start menu or quick settings is open may show the change late.

## Desktop widgets

Off by default. Add one in **Settings... > Desktop widgets**, or right-click between two icons on the Dock and choose **Desktop widgets**. There is a round clock, the date with the time in large digits, a calendar, an agenda, a player, and the weather.

- They stay on the wallpaper, above its icons and behind every window, also after Windows key+D
- Drag a widget to move it, also to another screen. It lines up with the other widgets and the edges of the screen, and keeps its place
- Right-click it to change its size, give the clock a second hand, remove it, or hide all widgets. The page in Settings lists them all, with the same choices
- The calendar shows other months with its arrows or the mouse wheel, and goes back to this month the next day
- The agenda shows your next appointments with their time and place, from calendar files (`.ics`), or from the secret link of an online calendar such as Google Calendar, which it reads every 30 minutes. OpalShell never changes a calendar
- The player shows the cover, title and position of what is playing in a music app or a browser, with its buttons. It works with the status island turned off too
- The weather shows the temperature at a place you choose in Settings, and the next hours and days in the larger sizes. It is the same place and forecast as in the menu bar, and works without the menu bar too
- Press **Ctrl+Alt+W** to bring them to the front and use them from the keyboard: arrow keys to choose, Enter for the menu, Esc to go back. Change the shortcut in Settings

## The Windows taskbar

OpalShell leaves the Windows taskbar alone unless you turn on **Hide the Windows taskbar**. That also hides the clock and the icons beside it, which the [menu bar](#the-menu-bar) can show instead. The two settings are separate. Start, quick settings and notifications still open with the Windows key, Windows+A and Windows+N.

The taskbar comes back when OpalShell closes, even if it crashes or is stopped in Task Manager: while the taskbar is hidden, a second, small `OpalShell.exe` waits to put it back. If you are ever left without a taskbar, press Windows+R and run `OpalShell.exe --restore-taskbar` with its full path, or start OpalShell again and turn the option off.

## Build and run
You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

In PowerShell, from this folder:

```
.\dev.ps1 check
.\dev.ps1 run
```

Run `.\dev.ps1` to see all the commands.

`.\dev.ps1 publish` makes an installer and a zip in `artifacts`. The installer needs no administrator rights and puts OpalShell in `%LOCALAPPDATA%\Programs\OpalShell`. To update, run a newer one. To uninstall, use Windows' **Settings > Apps > Installed apps**; it asks whether to keep your settings. Neither file is signed yet, so Windows may warn about it.

To close it, right-click the dock and choose **Quit OpalShell**, or run `OpalShell.exe --quit`.

## Settings
Restart OpalShell after changing `settings.json` by hand. If the file can't be read, for example after a typing mistake, OpalShell goes back to the last good version, `settings.backup.json`, and keeps yours as `settings.json.bad`. To start over with the defaults, quit OpalShell and delete `settings.json`.

- **Pinned apps:** easiest from the Dock itself. They are stored in `%APPDATA%\OpalShell\settings.json`, under `pins`. Use the path of a program, file or folder, a web address, or `shell:AppsFolder\` followed by an `AppID` from the PowerShell command `Get-StartApps`. In JSON, write each `\` as `\\`.
- **Start with Windows:** right-click the dock. If you move the OpalShell folder, turn it on again. If you use the zip, turn it off before deleting the folder; the uninstaller does that for you. It is also in Settings.
- **Themes:** copy `themes\opal.json` from the `OpalShell.exe` folder to `%APPDATA%\OpalShell\themes`, give it a new file name and `name`, and edit its sizes, colors, magnification and animation speed. `barItemSize` and `barItemSpace` set the sizes of the menu bar. `surface` has the colors of everything that opens, such as the launcher, panels and Settings; without it they use `labelBackground`. `barTint` and `barBorder` are optional colors for the menu bar, `glint` has those of the line that marks what is in use, and `vertical` runs colors from top to bottom, as in `onyx.json`. `"blur": false` shows what is behind without blurring it. It appears in the **Theme** menu. After an edit, choose it again to see the change.
- **Languages:** add or change one with a text file in `%APPDATA%\OpalShell\languages`. The [translation guide](docs/TRANSLATING.md) explains how.
- **An icon for one app:** right-click it and choose **Choose icon...**. PNG, ICO, JPG, WebP, BMP and GIF work; a square image of 256 pixels or more with a transparent background looks best. OpalShell keeps a copy in `%APPDATA%\OpalShell\chosen-icons`, so you can move the original. **Use original icon** goes back. Profiles don't include these images.
- **Your own icons by name:** put a PNG or ICO in `%APPDATA%\OpalShell\icons`, named after the program: `zoom.png` for `Zoom.exe`. It is used with every icon pack. For a whole set that you can switch to, make an [icon pack](docs/ICON-PACKS.md).
- **Profiles:** right-click and choose **Profile**. A profile is one file with your pinned apps and theme. Importing replaces both, after saving your current setup to `%APPDATA%\OpalShell\before-import.json`; import that file to go back. Apps that aren't installed are left out. For safety, so are network paths and files that aren't programs, except when you import your own `before-import.json`.
- **Another settings folder:** start with `--data <folder>`, useful for testing.
- **Log:** `%LOCALAPPDATA%\OpalShell\opalshell.log`

OpalShell makes four kinds of network connections:

- **Updates:** once a day, it asks GitHub which version is the newest. It sends its own version, and nothing about you. You can turn this off in **Settings... > About**.
- **Lyrics**, off by default: it sends the title, artist and length of the songs you play to [lrclib.net](https://lrclib.net), and nothing else about you.
- **Weather**, off by default: it sends the coordinates of the place you chose, to about a kilometer, to [open-meteo.com](https://open-meteo.com) once an hour, for the menu bar and the widget together. When you look for a place in Settings, it sends the name you typed. It never asks Windows where you are.
- **Online calendars**, only if you add a link for the agenda: while that widget is on, it asks the service of your calendar for it every 30 minutes, and once when you add it. It sends the link and nothing about you.

As with any website, these services see your IP address.

## Code
| Folder | Contains |
|---|---|
| `languages` | All text that people see, one file for each language |
| `icons` | The icon pack that comes with OpalShell |
| `fonts` | The fonts that come with OpalShell |
| `logo` | The logo, and the icon made from it |
| `installer` | The installer, for [Inno Setup](https://jrsoftware.org/isinfo.php) |
| `src/OpalShell.Core` | Layout, dock items, settings, themes and languages. No Windows calls. |
| `src/OpalShell.Platform` | Windows APIs: open windows, window events, icons |
| `src/OpalShell.Settings` | The Settings window |
| `src/OpalShell.App` | The dock window and its drawing |
| `tests/OpalShell.Core.Tests` | Tests for the core |

## More
- [User guide](docs/USER-GUIDE.md)
- [Roadmap](docs/ROADMAP.md): what is done and what comes next
- [Changelog](CHANGELOG.md)
- [Contributing](CONTRIBUTING.md), [translating](docs/TRANSLATING.md) and [making icon packs](docs/ICON-PACKS.md)
- [Security policy](SECURITY.md)
- [Plan](docs/PLAN.md): goals, design and measurements

## License
[MIT](LICENSE). Parts are adapted from MacDock; see [third-party notices](THIRD-PARTY-NOTICES.md). The package also contains a few files of .NET and the Windows SDK that are not open source. The installer asks you to accept Microsoft's terms for them; by using the zip you accept them too: [.NET Library](licences/dotnet-library.txt) and [Windows SDK](licences/windows-sdk.txt). The **About** page in Settings shows every license. The logo was designed for OpalShell with ChatGPT, then redrawn as SVG.
