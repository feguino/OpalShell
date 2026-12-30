# User guide

OpalShell adds a dock to Windows 11: a bar with your favorite apps. It can also show an app launcher and a menu bar at the top of the screen. Everything runs on your PC, without an account.

![The Dock, with the pointer on Terminal](images/dock.png)

- [Install OpalShell](#install-opalshell)
- [Use the Dock](#use-the-dock)
- [Open any app with the launcher](#open-any-app-with-the-launcher)
- [Add the menu bar](#add-the-menu-bar)
- [Make it yours](#make-it-yours)
- [Use it from the keyboard](#use-it-from-the-keyboard)
- [Solve common problems](#solve-common-problems)
- [Update or uninstall](#update-or-uninstall)

## Install OpalShell

You need a 64-bit PC with Windows 11. You don't need administrator rights.

> The first version isn't published yet. Until then, you can [build OpalShell yourself](../README.md#build-and-run).

1. Download the file that ends in `-setup.exe` from the [releases page](https://github.com/feguino/OpalShell/releases).
2. Open it. Windows may say **Windows protected your PC**, because the file isn't signed yet. If you downloaded it from the page above, choose **More info**, then **Run anyway**.
3. Read and accept Microsoft's terms for the few files in OpalShell that aren't open source, then choose **Install**.

The Dock appears at the bottom of your main screen, just above the Windows taskbar. To have it there each time you sign in, open **Settings... > General** and turn on **Start with Windows**.

**Without installing:** download the `.zip` file instead, unpack it, and open `OpalShell.exe`. By using it you accept the same terms: [.NET Library](../licences/dotnet-library.txt) and [Windows SDK](../licences/windows-sdk.txt).

## Use the Dock

| To | Do this |
|---|---|
| Open an app | Click its icon |
| Go to an app that is open | Click its icon. Click again to minimize it, or to go to its next window if it has several |
| Keep an open app on the Dock | Right-click it and choose **Pin to Dock** |
| Take an app off the Dock | Right-click it and choose **Unpin from Dock** |
| Change the order | Drag the icons |
| Put a line between two icons | Right-click between them and choose **Add to Dock > Separator**. Drag it to move it. Right-click it to remove it |
| Open a file with an app | Drop the file on the middle of the app's icon |
| Pin an app, file, folder or web link | Drop it between two icons |

A dot under an icon means that the app is open. A wider mark shows the one you are using. Open apps that you haven't pinned are at the end, after a thin line.

**See an app's windows.** Rest the pointer on an open app. Click a window to go to it, or its cross to close it.

![A preview of the Calculator window above the Dock](images/preview.png)

**See what is new.** A badge shows the number of unread messages, for apps that put it in their window title. A dot means that an app wants your attention.

### The Dock's own menu

Right-click between two icons, or at either end of the Dock. Right-clicking an icon opens that app's menu instead.

![The Dock's menu](images/menu.png)

From **Add to Dock** you can pin a file, a folder, a web link that you have copied, the app launcher, or the Recycle Bin. Drop files on the Recycle Bin to move them there.

**Bring your pins from the Windows taskbar:** choose **Add to Dock > From the taskbar...**, untick what you don't want, and choose **Add**. The taskbar keeps its pins. Windows has no official way to read them, so some may be missing: add those from the launcher, or drop them on the Dock.

Most options are also in Settings: right-click any icon and choose **Settings...**.

## Open any app with the launcher

The launcher shows all your apps. It is off until you add a way to open it. Do one or both:

- turn on **Show a button on the Dock** in **Settings... > App launcher**
- choose a shortcut, such as Ctrl+Alt+A, in **Settings... > Keyboard shortcuts**

![The app launcher with pinned apps](images/launcher.png)

**Find an app:** open the launcher and type. Small typing mistakes are fine, and so are initials: "vsc" finds Visual Studio Code. Press Enter to open the selected app.

**Pin the apps you use most:** choose **All apps**, right-click an app and choose **Pin to launcher**. The launcher then opens with your pinned apps. Drag them to change the order. These pins are separate from the Dock's.

**Group pinned apps:** drag one onto the middle of another, then type a name for the folder.

**Change the layout:** in **Settings... > App launcher**, choose the number of columns and the space between rows. To see only icons, turn off **Show the names of pinned apps**. The name of the selected app then shows at the bottom.

**More for one app:** right-click it to pin it to the Dock, run it as administrator, or open its file location.

At the bottom are your account, OpalShell's settings, your user folder, and the power menu to lock, sign out, sleep, restart or shut down.

## Add the menu bar

The menu bar is a thin strip at the top of the screen. It is off at first. Turn it on in **Settings... > Menu bar**.

Under **Size** on the same page, one slider makes its items larger or smaller, and the bar's height with them. The other sets the space between them.

To leave its space to your windows, set **Hide automatically** on the same page to **When a window overlaps** or **Always**. Rest the pointer at the very top of the screen to bring the bar back. It waits as long as the Dock does: see [the delays](#make-it-yours).

![The right end of the menu bar, with the calendar open](images/menu-bar.png)

| Item | What it does |
|---|---|
| Active app | Click to maximize, minimize or close its window, or move it to the next screen |
| Status island | In the middle: what is playing in a music app or a browser. Click to pause, skip, move to another place or [change the volume](#control-the-music). Shown while a player is open. A [timer](#set-a-timer) and new [notifications](#see-new-notifications) show here too, as do [device alerts](#see-what-happens-to-your-devices), and apps that [use the microphone or camera](#see-which-app-uses-the-microphone-or-camera) |
| Tray icons | The icons that apps put beside the Windows clock. Those that Windows hides are behind the arrow |
| Keyboard language | Click for your languages and the layout of each, and choose one. Shown if you have more than one |
| Processor, Memory, System drive | How busy the processor is, and how full the memory and the drive with Windows are. Click any of them for the details of all |
| Download speed, Upload speed | What is coming in (↓) and going out (↑). Off until you turn them on in Settings |
| Weather | The temperature at a place you choose. Click for the next hours and days. Off until you [choose a place](#see-the-weather) |
| Bluetooth | Click to turn it on or off, to see your devices, and to [pair a new one](#pair-a-bluetooth-device) |
| Sound | Click for the volume, the microphone, [the devices and the apps](#choose-a-sound-device-and-change-the-volume-of-an-app), or turn the mouse wheel over the icon |
| Brightness | Click for a slider, or turn the mouse wheel over the icon |
| Network | Click for your connections, the Wi-Fi switch, and to [connect to a network](#connect-to-wi-fi) |
| Power | The charge of the battery, or a plug on a PC without one. Click for Windows' quick settings |
| Date and time | Click for a calendar, and for your notifications |

In **Settings... > Menu bar** you can choose how the date and time are written, and the first day of the week in the calendar. For a format of your own, choose **Your own format** and type it. The result shows while you type:

| Type | For | Example |
|---|---|---|
| `D`, `DD` | Day | 5, 05 |
| `ddd`, `dddd` | Day of the week | Mon, Monday |
| `M`, `MM`, `MMM`, `MMMM` | Month | 3, 03, Mar, March |
| `yy`, `yyyy` | Year | 26, 2026 |
| `H`, `HH` | Hour, up to 23 | 9, 09 |
| `h`, `hh` | Hour, up to 12 | 9, 09 |
| `mm` | Minutes | 05 |
| `A`, `a` | Half of the day | PM, pm |
| `[text]` | Words of your own | text |

`ddd D MMM, yy | hh:mm A` gives "Mon 28 Dec, 26 | 02:05 PM". There are no seconds, because the bar is drawn once a minute.

Right-click an item for more, such as **Mute** or **Task Manager**, or to hide it from the bar.

**Change the order.** Drag an item at the right to another place on the bar. The tray icons move together. The active app and the status island keep their places.

In Settings you can turn items off, and choose the screens that have the bar.

### Set a timer

1. Click the date and time, then the stopwatch at the top of the calendar. Or right-click an empty part of the menu bar and choose **Set a timer**.
2. Choose a length, or type the number of minutes.
3. Press **Start** or Enter.

The time left shows in the middle of the bar. Click it to pause, add a minute or cancel. When the time is up, the island says so and Windows' alarm sound plays for up to 30 seconds. Click the island to stop it.

There is one timer at a time. It is lost if you close OpalShell or turn off the menu bar.

### Control the music

Click the title in the middle of the bar for the player's buttons, the position and the volume of the PC. Shuffle and repeat show too if the player has them. Repeat goes from off to all, to this track, and off again.

Without opening anything:

- turn the mouse wheel down on the title for the next track, and up for the previous one
- middle-click the title to pause, and again to go on

The wave beside the title moves while music plays. It is only a sign that something is playing, and doesn't follow the sound itself. If **Animation effects** are off in Windows, it stands still.

After three seconds of pause, only the wave stays, as five dots. Rest the pointer on it to see the title. The title comes back when the music does.

If something else is playing when you pause, the bar goes over to that, and the next click is for that player.

#### Lyrics

The bar can show the line that is being sung in place of the title, and the panel shows the lines around it. Turn on **Lyrics of the song** in **Settings... > Menu bar**, below the status island.

It is off at first, because the lyrics come from the internet. While it is on, OpalShell sends the title, artist and length of each song you play to [lrclib.net](https://lrclib.net). It does that only for tracks that name an album, so not for videos. Not every song has lyrics there.

### See new notifications

A new notification shows in the middle of the bar for a few seconds. Rest the pointer on it to keep it there. Click it to read all of it, open the app that sent it, or dismiss it. Dismissing also removes it from Windows' own list.

Windows still shows its own message in the corner of the screen. While Do Not Disturb is on, the bar shows no notifications. To turn them off in the bar, untick **New notifications** in **Settings... > Menu bar**.

### Choose a sound device and change the volume of an app

![The sound panel, with the volume, the microphone and the sound devices](images/sound.png)

Click the sound icon in the menu bar. Below the sliders are all devices that are ready for use.

- **Use a device:** click it. It is then used for everything, also for calls.
- **Use one device for music and another for calls:** click the arrow beside a device, and choose what to use it for.
- **Change the volume of one app:** click the arrow beside the device it plays on. Each app that uses the device has its own slider, and a click on its icon mutes it. An app is listed once it has played something.

Esc goes back. If Windows doesn't let OpalShell choose a device, its sound settings open instead.

### Pair a Bluetooth device

1. Turn the device on, keep it close, and make it ready to pair. Its manual says how; often you hold a button until a light blinks.
2. Click the Bluetooth icon in the menu bar. OpalShell looks for devices for as long as the panel is open.
3. Click the device under **Nearby**, then **Pair**. If it isn't listed, try **Show devices without a name**.
4. If a code shows, follow what the panel says: compare it with the one on the device, or type it there.

Pair only devices you know. To remove a device, click it under **Paired**: that opens Windows' settings.

### Connect to Wi-Fi

1. Click the network icon in the menu bar.
2. Click a network under **Wi-Fi**. Type its password if the panel asks for it.
3. Click **Connect** or press Enter.

The password goes straight to Windows, which saves it as usual. OpalShell doesn't keep it. Windows connects by itself the next time, except to networks without a password.

- **No networks are listed.** Windows shows them only if desktop apps may use your location. If that is why, the panel says so and has a button for that page of Windows' settings.
- **Work or school networks** that need a user name or a certificate open in Windows instead.
- **To disconnect,** click the network you are connected to, then **Disconnect**.
- **To copy the address of this PC,** click the connection at the top of the panel.

### See the weather

1. Open **Settings... > Menu bar** and go to **Weather**.
2. Type the name of a place next to **Place to show**, and click **Find** or press Enter.
3. Click the right one. The weather appears in the menu bar beside the system information.

Click it for the next hours and days. The hours are those of the place itself. **Temperature** in the same settings changes between Celsius and Fahrenheit. A new forecast comes once an hour; for one right now, right-click the weather and choose **Refresh the weather**.

The weather comes from [Open-Meteo.com](https://open-meteo.com). OpalShell sends it the name you type when you search and, while the weather is on, the coordinates of the place you chose, to about a kilometer. It never asks Windows where you are. To stop, turn off **Weather** in the list of items, and remove the [weather widget](#choose-a-place-for-the-weather) if you have it.

### Share your internet with a hotspot

1. Click the network icon in the menu bar and turn on **Mobile hotspot**. This can take a few seconds, and Wi-Fi has to be on.
2. On the other device, connect to the name that shows below the switch.

For the password, or to change the name, click that line: it opens Windows' settings. Windows can turn the hotspot off by itself after a few minutes without devices. The switch is there only while this PC has internet to share.

### See what happens to your devices

The middle of the bar says for a few seconds when:

- a Bluetooth device connects or disconnects
- you plug in the charger or unplug it
- the battery is down to 20%
- the sound moves to another device, such as your headphones

Click the message for the matching page of Windows' settings. To turn these off, untick **Devices** in **Settings... > Menu bar**, below the status island.

### See which app uses the microphone or camera

While an app uses the microphone or the camera, the middle of the bar shows a symbol for each and the name of the app. With more apps, it shows how many others there are: rest the pointer on it to see them all. It goes away when they stop.

Click it for Windows' privacy settings, where you choose which apps may use them. To turn this off, untick **Microphone and camera** in **Settings... > Menu bar**, below the status island.

### Hide the Windows taskbar

With the Dock and the menu bar on, you may not need the taskbar. Turn on **Hide the Windows taskbar** in **Settings... > Dock**. The Windows key still opens Start, Windows+A opens quick settings, and Windows+N opens notifications. The taskbar comes back when OpalShell closes.

## Put widgets on the desktop

Widgets are cards on your wallpaper, behind all windows. There are six kinds:

- **Clock:** a round clock with hands, small or large
- **Date:** the weekday and the date, with the time in large digits, small or medium. They are written as in your region, which you choose in Windows' settings
- **Calendar:** the month, with today marked, small or large. Click an arrow or turn the mouse wheel over it for another month. **Today** in its right-click menu goes back, and so does the next day. From the keyboard, press Page Up or Page Down. Weeks start on the day chosen in **Settings... > Menu bar**
- **Agenda:** your next appointments, up to a year ahead, with their time and place, medium or large. The ones that have begun are in heavier letters. It needs a [calendar file or a link](#choose-calendars-for-the-agenda)
- **Player:** the cover, title and position of what is playing in a music app or a browser, with buttons for the previous track, pause and the next one. Click the line to go to another place in the track. A button is faint if the player doesn't offer it. The buttons are also in its right-click menu, for the keyboard
- **Weather:** the temperature at a place you choose, small, medium or large. The medium size has the next four days too, and the large one the next hours. It needs the internet, and shows nothing until you [choose a place](#choose-a-place-for-the-weather)

1. Open **Settings... > Desktop widgets**.
2. Click **Add** next to the one you want. It appears at the top right of the screen where Settings is, or below the widgets that are already there.
3. Press Windows key+D to see it, and drag it where you want it. It lines up with other widgets and the edges of the screen.

You can also right-click between two icons on the Dock and choose one under **Desktop widgets**.

Right-click a widget for its **Size**, if it has more than one, the **Second hand** of a clock, or to remove it. **Move with the arrow keys** moves it without a mouse: Enter puts it down, and Esc puts it back.

To see your widgets, press Windows key+D, or Ctrl+Alt+W to bring them in front of your windows. The page in Settings lists all your widgets, also those of a screen that isn't connected. **Show the widgets** there, or **Desktop widgets > Show them** in the Dock's menu, hides them all, and brings them back at the same places. If you unplug a screen, its widgets wait for it.

### Choose a place for the weather

1. Add the **Weather** widget, then click it. **Settings... > Desktop widgets** opens.
2. Go to **Weather**, type the name of a place next to **Place to show**, and click **Find** or press Enter.
3. Click the right one.

The [menu bar](#see-the-weather) shows the weather for the same place, but only if you turn it on there. A new forecast comes once an hour; for one right now, right-click the widget and choose **Refresh the weather**. If the service can't be reached, the widget goes on with the last forecast for up to a day, and says when that was made. To stop asking the service, remove the widget and turn off **Weather** in the menu bar.

### Choose calendars for the agenda

Add the agenda, and click it. Settings opens at **Calendars for the agenda**. You can add up to ten links and ten files.

**A link** keeps itself up to date. This is the best choice for Google Calendar:

1. Open [Google Calendar](https://calendar.google.com) on the web. Under **My calendars**, point at your calendar, click the three dots, and choose **Settings and sharing**.
2. Under **Integrate calendar**, copy **Secret address in iCal format**. If it isn't there, whoever manages your account at work or school has turned it off.
3. In OpalShell's Settings, paste it at **Link to a calendar**, and click **Add**.

Outlook.com and iCloud have such links too: publish or share the calendar, and copy the link for **ICS**, or the one that starts with `webcal://`. For iCloud, that makes the calendar public to anyone with the link.

Anyone who has the link can read your calendar, so keep it to yourself. OpalShell saves it encrypted, for your Windows account on this PC only. It reads the calendar every 30 minutes while the agenda is on, and can't change it. If the service can't be reached, the agenda keeps showing what it has, and after three hours says how old that is. It has to read the calendar again after each start.

**A file** ends in `.ics`. Most calendars can export one:

- **Google Calendar**, on the web: **Settings > Import & export > Export**. You get a `.zip` file. Extract it first
- **Classic Outlook:** open the calendar, then **File > Save Calendar**. Under **More Options**, choose the whole calendar

Then click **Choose a file...** in Settings.

A file stays as it was on the day you made it. For newer appointments, export it again to the same place with the same name. The agenda notices by itself.

If OpalShell can't read something in a calendar, such as an unusual way to repeat, the agenda says "Some appointments may be missing". It never guesses. Appointments that you have declined show too. Anyone who can see your desktop can read the agenda. To remove a calendar, use **Remove** in Settings: the calendar itself stays.

## Make it yours

Right-click any icon and choose **Settings...**. Changes show at once.

![The Appearance page in Settings](images/settings.png)

**Appearance**
- **Theme:** Opal is dark, Pearl is light and Onyx is dark glass. Everything in OpalShell follows it, also Settings. **Match Windows** switches between your last light and dark themes when Windows does.
- **Accent color:** what marks the active app, sliders, switches and what is selected. Take it from the theme or from Windows, or choose your own.
- **Font:** choose one from the list, or any font on your PC with **Other font...**.
- **Icons:** use OpalShell's icons, apps' own icons, or a pack of your own. See [how to make an icon pack](ICON-PACKS.md).
- **Background:** make the Dock and the menu bar more or less transparent, with or without blur.

**Dock**
- **Size and motion:** set the icon size, the spacing, how much icons grow under the pointer, and the animation time.
- **Position on screen:** put the Dock at the bottom, left or right. With several screens, choose which one has it, or show it on all.
- **Hide automatically:** the Dock slides away when you aren't using it. Choose **Always**, or **When a window overlaps** to hide it only while a window is over its place. Rest the pointer at the edge of the screen to bring it back. Two sliders set how long it waits before it shows and before it hides. To keep it in sight at other times too, turn on **Show it on the desktop**, for when no window is in use, or **Show it with the app launcher**, which makes it easy to drag apps onto it.
- **Genie effect:** a window you minimize with its own button, its Dock icon or the menu bar bends into that icon. Click the icon and it comes back out. For Windows key+Down, M and D, also turn on **Also from the keyboard**: OpalShell then hears every key you press, but keeps only whether the Windows key is down. While this is on, windows also snap and maximize without an animation when you use the Windows key. With M and D, only the window in use bends. A window minimized by touch or on a screen without the Dock goes the usual way. So does one whose button you click as soon as the pointer gets there. So does every window if Windows' animation effects are off.

**One app's icon:** right-click the app and choose **Choose icon...**. A square picture with a transparent background looks best. **Use original icon** goes back.

**Language:** OpalShell is in English, Spanish and French, and follows the language of Windows. Choose another in **Settings... > General**, or [add your own](TRANSLATING.md).

**Keep or share your setup:** **Export...** in **Settings... > General** saves your pinned apps and theme in one file, called a profile. **Import...** replaces yours with those in a file, after showing you what it contains. Your setup from before is saved, and the question tells you where. Import that file to go back.

You can also [write your own theme](../README.md#settings).

## Use it from the keyboard

| Press | To |
|---|---|
| Ctrl+Alt+D | Go to the Dock |
| Ctrl+Alt+B | Go to the menu bar, if it is on |
| Ctrl+Alt+W | Go to the desktop widgets, if there are any. Press it again to go back |
| Your own shortcut | Open the launcher |
| Arrow keys | Move between items |
| Enter | Open the item |
| Menu key or Shift+F10 | Open the item's menu |
| A letter, on the Dock | Go to the next app that starts with it |
| Ctrl+arrow, on the Dock | Move the app. On the menu bar, Ctrl+Left and Ctrl+Right move an item at the right. In the launcher, Ctrl+Left and Ctrl+Right move a pinned app |
| Tab, in the launcher | Go to **All apps**, or to the buttons at the bottom |
| F2, in the launcher | Rename the selected folder |
| Esc | Go back |

You can change the first four in **Settings... > Keyboard shortcuts**, where the other keys are listed too. OpalShell also works with screen readers and with Windows' contrast themes.

## Solve common problems

**The taskbar hasn't come back.** It returns by itself, even after a crash. If it doesn't, press Windows+R, paste this and press Enter:

```
"%LOCALAPPDATA%\Programs\OpalShell\OpalShell.exe" --restore-taskbar
```

If you use the zip, write the path of your own `OpalShell.exe` instead.

**I can't see the Dock.** It hides while an app fills the whole screen. If **Hide automatically** is on, rest the pointer at the edge of the screen, or just beside the taskbar if that is on the same edge. Otherwise, open OpalShell from the Start menu: that starts it, or opens its Settings if it is already running.

**I can't find the Dock's menu.** Right-click between two icons, or at either end of the Dock. Settings has the same options, and is in the menu of every icon.

**A keyboard shortcut does nothing.** Another program may be using it. Choose a different one in **Settings... > Keyboard shortcuts**, which tells you if a shortcut is taken.

**An app has no badge.** Windows doesn't let OpalShell see the badges on the taskbar. It can show a number only when the app puts one in its window title, such as "(3) Discord".

**Tray icons are missing from the menu bar.** Look behind the arrow first. Right-click the arrow to choose in Windows which icons stay visible. A Windows update can also stop them from working, because Microsoft doesn't document how they work. If that happens, turn off **Hide the Windows taskbar** to use the taskbar's own, and [tell us](https://github.com/feguino/OpalShell/issues).

**The brightness icon, or one of the screens, is missing.** OpalShell can change a separate screen only if that has DDC/CI. Look for it in the screen's own menu, and turn it on. Some screens, cables and docks don't have it.

**No notifications show in the menu bar.** Turn off Do Not Disturb, and look in Windows' **Settings > Privacy & security > Notifications** whether apps may read them.

**The keyboard language doesn't change.** The menu bar can't change it for a program that runs as administrator, and says so. Press Windows+Space instead.

**An app shows its own icon, not a matching one.** OpalShell has icons only for some of Windows' own apps. Choose a picture for the app, or make an icon pack.

**OpalShell doesn't start with Windows.** Turn **Start with Windows** on again in Settings. This is needed if you use the zip and have moved its folder.

**I want to start again with the default settings.** Quit OpalShell, press Windows+R, and open `%APPDATA%\OpalShell`. Move `settings.json` to another folder, then open OpalShell.

**Something else is wrong.** [Report it](https://github.com/feguino/OpalShell/issues), with the version from **Settings... > About** and what you did. The log helps too: press Windows+R and open `%LOCALAPPDATA%\OpalShell\opalshell.log`. It can contain your Windows user name, so read it before you share it. Report security problems [privately](../SECURITY.md).

## Update or uninstall

**Close OpalShell:** choose **Quit OpalShell** in the Dock's menu, or in **Settings... > General**.

**Update:** OpalShell asks GitHub once a day whether there is a newer version. If there is, the Dock's own menu shows **Get OpalShell** with its number. That opens **Settings... > About**, where you choose **Install**. OpalShell checks that the download comes from its makers, then opens the setup, which closes OpalShell and keeps your settings.

If there is no **Install** button, choose **Open its page**, download the setup file there and open it yourself. That is so for the zip version, and for copies you built.

To look right away, choose **Check now** in **Settings... > About**. To stop the daily question, turn off **Look for a new version once a day** there.

**Uninstall:** in Windows, open **Settings > Apps > Installed apps**, find OpalShell and choose **Uninstall**. It asks whether to keep your settings.

**Remove the zip version:** turn off **Start with Windows**, quit OpalShell, and delete its folder. Your settings are in `%APPDATA%\OpalShell`; delete that too if you don't want to keep them.
