# Third-party notices

## MacDock

Parts of OpalShell are adapted from [MacDock](https://github.com/gadgetcue/MacDock) at commit `592fb6f`.

| OpalShell file | Adapted from |
|---|---|
| `src/OpalShell.Platform/AppWindows.cs` (which windows count as apps) | `mac-dock/MacDock.cs`, `EnumerateRunningWindows` |
| `src/OpalShell.App/themes/onyx.json` (colours and sizes) | `mac-dock/MacDock.cs`, `DrawDock`, and `mac-dock/TopBar.cs`, `DrawBar` |

The Settings window's arrangement, a sidebar beside groups of rows, follows MacDock's. Its code is OpalShell's own.

MacDock's licence:

```
MIT License

Copyright (c) 2026 gadgetcue

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
