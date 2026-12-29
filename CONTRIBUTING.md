# Contributing to OpalShell

Thank you for helping. Bug reports, ideas, code, themes and documentation are all welcome.

## Before you start

- For a bug, open an issue with your Windows version, the steps to reproduce it and what you expected. Add the relevant lines from the log, without personal information.
- For a feature, check the [roadmap](docs/ROADMAP.md) first, then open an issue before writing much code. Features under [What to drop](docs/PLAN.md#what-to-drop) were left out on purpose.
- For a security problem, follow the [security policy](SECURITY.md) instead of opening an issue.
- For a translation, read the [translation guide](docs/TRANSLATING.md). It needs no code.

## Set up

You need Windows 11, Git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). In PowerShell, from the project folder:

```
.\dev.ps1 doctor
.\dev.ps1 run -TestData
```

`doctor` checks that your PC is ready. `run -TestData` starts the Dock with throwaway settings, so your own setup isn't touched.

If PowerShell says that running scripts is disabled, allow them for the current window only: `Set-ExecutionPolicy -Scope Process RemoteSigned`.

## Commands

| Command | What it does |
|---|---|
| `.\dev.ps1 build` | Builds everything |
| `.\dev.ps1 test` | Builds and runs the tests; add `-Filter <name>` for some of them |
| `.\dev.ps1 check` | Builds and tests as GitHub does |
| `.\dev.ps1 run` | Builds and starts the Dock |
| `.\dev.ps1 stop` | Closes the Dock |
| `.\dev.ps1 log` | Shows the end of the log |
| `.\dev.ps1 settings` | Opens the settings folder |
| `.\dev.ps1 publish` | Makes an unsigned installer and zip for testing on another PC. With `-TestData`, an installer for a separate "OpalShell Test" |
| `.\dev.ps1 clean` | Deletes build output |

## Rules for code

- Put logic that doesn't need Windows in `OpalShell.Core`, with tests. Windows calls go in `OpalShell.Platform`.
- React to Windows events instead of checking repeatedly on a timer.
- Keep slow work, such as loading icons, off the UI thread.
- A feature that is turned off must create no windows, timers or threads.
- Never leave a `catch` block empty. Catch only what you expect, and log it.
- Before you change how something looks, read the [design notes](design/README.md).
- Put visible text in `languages/en.json`, not in the code. The [translation guide](docs/TRANSLATING.md#for-developers) says how.
- To change the logo, edit the SVG files in `logo/`, then run `.\logo\make.ps1` to make the icon again. Sizes under 32 pixels have their own drawings: the same shell, without the tile and with wider gaps.
- To change an icon, edit its SVG file in `icons/opalshell/drawings`, then run `.\icons\make.ps1`. Add only images that may be shared, and note their source in [`icons/README.md`](icons/README.md).
- Treat themes, profiles, icon packs, languages and other files from users as untrusted.
- Add a library only if it is really needed, and discuss it first.
- Build warnings count as errors.

## Pull requests

1. Keep each one small and about one thing.
2. Run `.\dev.ps1 check`.
3. Try the change on Windows 11 and say what you tested. Include a screenshot if it changes how something looks.
4. Update the [changelog](CHANGELOG.md), the README if users will notice, and tick the task in the [roadmap](docs/ROADMAP.md).

Don't include build output, logs, personal settings or passwords.

## Other people's work

If you adapt code from another project, check that its license allows it, then add the source file and commit to [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). For icons and images, record where they came from and their license. Don't copy MacDock's icons, name or logo, or Apple's artwork.

Your contributions are published under the project's [MIT license](LICENSE).

## Releases (maintainers)

1. Set `<Version>` in `Directory.Build.props`, update the changelog, and merge.
2. Tag that commit with the same version, such as `v0.1.0`, and push the tag.
3. GitHub builds, tests and packages it, then prepares a draft under **Releases**. Nothing is public until you publish the draft.
4. Check that the workflow ran from your own commit. Then download the setup file from the draft and run `.\dev.ps1 sign -File <setup>`. It asks for the password of your key and writes a `.sig` file beside the setup.
5. Add the `.sig` file to the draft, then publish it. Without it, OpalShell refuses to install the update.

The key is made once, with `.\dev.ps1 sign-key`, before the first release. It writes the private key to your user folder, protected by a password, and the public one to `UpdateKey.cs`, which you commit. Keep a copy of the private key in another safe place, and never put it on GitHub. If you lose it, installed copies can't be updated from within OpalShell anymore: people have to download the next version themselves.

To rehearse without a release, open **Actions > Release** and choose **Run workflow**.
