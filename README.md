# OpalShell

A fast, customisable dock for Windows 11. Free and open source.

**Status:** early prototype. It works, but expect rough edges and missing features.

## What works
- Pinned apps, plus any other running apps after a separator
- Dots under running apps, and a wider mark under the active one
- Click to open an app, bring it to the front, minimise it, or go to its next window
- Magnification drawn by the Windows compositor
- Hides while a full-screen app is open
- Drag to reorder. Drag a running app across the separator to pin it
- Right-click an app to pin or unpin it
- **Start with Windows**, in the right-click menu (off by default)
- App names above the icon under the pointer
- One theme, Opal

OpalShell sits above the Windows taskbar and doesn't change it.

## Build and run
You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet test
dotnet run --project src/OpalShell.App -c Release
```

To close it, right-click the dock and choose **Quit OpalShell**, or run `OpalShell.exe --quit`.

## Settings
Restart OpalShell after changing a file by hand.

- **Pinned apps:** easiest from the Dock itself. They are stored in `%APPDATA%\OpalShell\settings.json`, under `pins`. Use a program's path, or `shell:AppsFolder\` followed by an `AppID` from the PowerShell command `Get-StartApps`. In JSON, write each `\` as `\\`.
- **Start with Windows:** right-click the dock. If you move the OpalShell folder, turn it on again. Turn it off before deleting OpalShell.
- **Theme:** `themes\opal.json` next to `OpalShell.exe`: sizes, colours, magnification and animation speed.
- **Another settings folder:** start with `--data <folder>`, useful for testing.
- **Log:** `%LOCALAPPDATA%\OpalShell\opalshell.log`

OpalShell makes no network connections.

## Code
| Folder | Contains |
|---|---|
| `src/OpalShell.Core` | Layout, dock items, settings and themes. No Windows calls. |
| `src/OpalShell.Platform` | Windows APIs: open windows, window events, icons |
| `src/OpalShell.App` | The dock window and its drawing |
| `tests/OpalShell.Core.Tests` | Tests for the core |

See the [plan](docs/PLAN.md) for what comes next.

## Licence
[MIT](LICENSE). Parts are adapted from MacDock; see [third-party notices](THIRD-PARTY-NOTICES.md).
