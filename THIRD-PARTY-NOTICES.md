# Third-party notices

## MacDock

Parts of OpalShell are adapted from [MacDock](https://github.com/gadgetcue/MacDock) at commit `592fb6f`.

| OpalShell file | Adapted from |
|---|---|
| `src/OpalShell.Platform/AppWindows.cs` (which windows count as apps) | `mac-dock/MacDock.cs`, `EnumerateRunningWindows` |
| `src/OpalShell.App/themes/onyx.json` (colours and sizes) | `mac-dock/MacDock.cs`, `DrawDock`, and `mac-dock/TopBar.cs`, `DrawBar` |

The Settings window's arrangement, a sidebar beside groups of rows, follows MacDock's. Its code is OpalShell's own.

MacDock is under the MIT licence: see [`licences/macdock.txt`](licences/macdock.txt).

## Fonts

The `fonts` folder has these fonts, unchanged. They are also in the package.

| Font | Files | Licence |
|---|---|---|
| [Inter](https://github.com/rsms/inter) 4.1 | `Inter-*.ttf`, from `Inter-4.1.zip` of that release | SIL Open Font License 1.1: [`licences/inter.txt`](licences/inter.txt) |
| [DM Sans](https://github.com/googlefonts/dm-fonts) 4.004 | `DMSans-*.ttf`, from `Sans/fonts/ttf` at commit `4412393` | SIL Open Font License 1.1: [`licences/dm-sans.txt`](licences/dm-sans.txt) |

## Included in the package

The package of OpalShell contains these, so that you don't have to install them. The source code doesn't.

| What | Licence |
|---|---|
| .NET, with its libraries for desktop apps, except the files in the next two rows | MIT. When the package is made, `dotnet.txt` and `dotnet-notices.txt` are copied from the version of .NET that is in it |
| Five files of .NET: `coreclr.dll`, `Microsoft.DiaSymReader.Native.amd64.dll`, `PresentationNative_cor3.dll`, `vcruntime140_cor3.dll` and `wpfgfx_cor3.dll` | Microsoft's .NET Library License, not open source: [`licences/dotnet-library.txt`](licences/dotnet-library.txt). They are unmodified. [Microsoft's list](https://github.com/dotnet/core/blob/main/license-information-windows.md) says which files these are |
| C#/WinRT (`WinRT.Runtime.dll`) | MIT: [`licences/cswinrt.txt`](licences/cswinrt.txt) |
| Windows SDK (`Microsoft.Windows.SDK.NET.dll`, and `D3DCompiler_47_cor3.dll`, which comes with .NET) | Microsoft's own terms, not open source: [`licences/windows-sdk.txt`](licences/windows-sdk.txt). Both files are unmodified, and [Microsoft's list](https://learn.microsoft.com/legal/windows-sdk/redist) allows sharing them as part of a program |

The installer is made with [Inno Setup](https://jrsoftware.org/isinfo.php), copyright Jordan Russell and Martijn Laan. It isn't part of OpalShell itself.

All these texts are in the `licences` folder of the package, and on the **About** page of the Settings window.
