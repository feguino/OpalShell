# Security policy

## Supported versions

OpalShell has no published release yet. Until version 1.0, only the latest code on `main` gets security fixes. After that, only the latest release will.

## Reporting a vulnerability

Please don't open a public issue. On GitHub, go to **Security > Report a vulnerability** in this repository, which sends a private report.

If that button is missing, open an issue that says only that you have a security report, with no details, and we will arrange a private way to send it.

Please include:

- the OpalShell version or commit, and your Windows version
- the steps to reproduce the problem, and what an attacker could do with it
- any file needed to show it, such as a theme or profile

Remove personal information first. Logs and settings can contain file paths with your Windows user name.

Please give us a reasonable time to fix the problem before you publish it. OpalShell is maintained by volunteers, so we can't promise a response time.

## What OpalShell does and doesn't do

A report showing that any of these is untrue is very welcome.

- It runs with your normal rights and never asks for administrator rights for itself. **Run as administrator** in the launcher starts the app you chose that way, and Windows asks you first.
- It makes no network connections of its own, except for updates and, if you turn them on, lyrics, the weather and online calendars. All use HTTPS and send OpalShell's version and the address of this project.
- **Updates:** it asks GitHub once a day which version is the newest, unless you turn that off in **Settings... > About**. It only tells you about a new version. It downloads one only when you choose **Install**, and opens it only if it has the signature of OpalShell's maintainer. The signature covers the version, size and SHA-256 of the file. The key that makes it is not on GitHub, so someone who takes over the project's page can't make OpalShell install a file of theirs. They could hide a new version from you. A build without a public key in `UpdateKey.cs`, and a copy that doesn't come from the installer, only offer the download page.
- **Lyrics** are off at first. If you turn them on, it asks lrclib.net, over HTTPS, for the songs you play, with their title, artist and length. It asks only about tracks that also name an album, so that the titles of videos in a browser are not sent. The answer is read as plain text of limited size, kept in memory and never saved, and no title is written to the log.
- **Weather**, in the menu bar and as a widget, is off until you choose a place. Looking for one in Settings sends the name you typed to open-meteo.com, only when you click **Find** or press Enter. While the weather is on, it sends the coordinates of the chosen place, rounded to about a kilometer, once an hour for both together. It never asks Windows for your location. The answer is of limited size, read as numbers, kept in memory and never saved. The place is in your settings file, and isn't written to the log or put in a profile. Open-Meteo says that it keeps its logs, with IP addresses and coordinates, for up to 90 days.
- Windows may use the network for it. On a company network, Windows may ask that network for your full name, which the launcher shows. Files and programs you pin from a network folder are read from there. If OpalShell crashes, Windows may send Microsoft an error report, as for any program; Windows' own privacy settings decide that.
- It doesn't record what you type, and doesn't watch the keyboard unless you turn on **Genie effect > Also from the keyboard**, which is off by default. Windows then tells OpalShell of every key you press. It reacts only to the Windows key, keeps only whether that is down, and saves and sends nothing. After you right-click an icon behind the menu bar's arrow, it notices the next click of the mouse, only to know when to close that panel. It stops when the panel closes. What you search for in the launcher is not saved.
- The launcher remembers which apps you open from it, how often and on which day, to put those first. That stays in `app-use.json` in the settings folder. Delete the file to start again.
- **The agenda** widget reads only the calendars you choose, and changes nothing in them. They are read as plain text of limited size, and a file made to keep OpalShell busy is given up. The appointments are kept in memory and never saved. Neither they nor the names of the calendars are written to the log or put in a profile. The paths are in your settings file. Anyone who can see your desktop can read the widget.
- **A link to an online calendar** works like a password: whoever has it can read that calendar. OpalShell saves it encrypted by Windows, so that only your Windows account on this PC can read it, and never writes it to the log or a profile. Programs that run as you can still read it. Only HTTPS links are accepted, and one that leads on to an insecure address is refused. The service is asked every 30 minutes while the agenda is on, without cookies or a sign-in. If a link gets into the wrong hands, reset it at the service.
- Themes, icon packs, languages and profiles are data. They can't contain code.
- A translation can change what OpalShell's messages say, so use language files only from people you trust.
- Importing a profile refuses network paths, and files other than programs. It lists any web links, and asks before changing anything.
- It changes the Windows taskbar only if you turn on **Hide the Windows taskbar**, and puts it back when it closes.
- It reads the clipboard only when you choose **Add to Dock > Copied web link**.
- While the menu bar shows tray icons, OpalShell receives the messages that programs send to the Windows taskbar, uses only the ones about tray icons, and passes them all on. It doesn't save them. Clicks on an icon go to the program that owns it.
- With Bluetooth in the menu bar, OpalShell asks Windows whether it is on and, while its panel is open, for the names of the connected devices. It saves neither.
- With the status island in the menu bar, OpalShell asks Windows for the title, artist, cover and position of what is playing. This includes videos in a browser. It saves and sends none of it.
- Windows draws the window previews. OpalShell doesn't read, save or send what they show.
- With the genie effect on, which it isn't by default, OpalShell follows where the pointer is, and takes a picture of a window when the pointer reaches its minimize button, when you press the Windows key with **Also from the keyboard** on, or when you minimize it from the Dock or the menu bar. It keeps the picture only in memory and never saves or sends it. It drops it when the window isn't minimized after all, or when the minimized window is back or closed.
- It writes only to its settings folder (`%APPDATA%\OpalShell`), its log and a note of your taskbar setting (`%LOCALAPPDATA%\OpalShell`), an update you chose to install (`update` in that folder, removed later), its own Windows startup entry if you turn that on, and any file you choose when exporting a profile.
- The installer writes only to `%LOCALAPPDATA%\Programs\OpalShell`, the Start menu, and your list of installed apps. The uninstaller removes those, the log and the startup entry, and deletes your settings only if you say so.

## Not a vulnerability

- Antivirus warnings about unsigned builds. Please report them as normal issues.
- Problems that need someone to already control your Windows account.
