# Making an icon pack

An icon pack is a folder of images that OpalShell shows instead of apps' own icons. You don't need to write code.

## Quick start

1. Right-click the Dock and choose **Icons > New icon pack...**. The same button is in Settings. A new folder opens, with a `pack.json` and a list of names for the apps on your Dock.
2. Put your images in that folder, named after their apps: `chrome.png`, `calculator.png`.
3. Open `pack.json` in Notepad and give the pack a name.
4. Right-click the Dock, choose **Icons**, then your pack.

After changing an image, choose the pack again to see it. An app without an image keeps its own icon.

## The folder

Your packs are in `%APPDATA%\OpalShell\icons`, which **Icons > Open icons folder** opens. Each folder with a `pack.json` is one pack:

```
icons\
  my-icons\
    pack.json
    chrome.png
    explorer.png
    trash_empty.png
    trash_full.png
    light\          optional: other images for light themes
      chrome.png
    dark\           optional: other images for dark themes
      chrome.png
  zoom.png          a single image, in no pack
```

- An image directly in `icons`, such as `zoom.png` above, is used with every pack and comes before the pack's own.
- To change the icon of one app only, it is easier to right-click it and choose **Choose icon...**. That comes before everything else.
- With **Icons > Apps' own icons**, neither packs nor single images are used.

## The images

- PNG or ICO. Square images of 512 pixels with a transparent background look best.
- OpalShell trims the empty border, so all icons come out the same size. A tile that fills the whole image is fine.
- Look at your icons on a light and on a dark Dock, and at 24 pixels: the menu bar shows them small.

## The names

Name an image after the app's program, without `.exe`: `zoom.png` for `Zoom.exe`. In Task Manager, right-click an app and choose **Go to details** to see its program.

For many apps there are easier names, and any of them works: `code.png` or `microsoft_visual_studio_code.png` for Visual Studio Code. They are listed in [`icons/names.json`](../icons/names.json), which is also in the `icons` folder beside `OpalShell.exe`.

| Name | For |
|---|---|
| `explorer`, `settings`, `store`, `terminal` | Parts of Windows |
| `calculator`, `calendar`, `clock`, `mail`, `notepad`, `sticky_notes`, `weather` | Apps that come with Windows |
| `trash_empty`, `trash_full` | The Recycle Bin. Draw both the same size, so it doesn't jump when it fills up |
| `launchpad` | The button of the app launcher |

## pack.json

```json
{
  "name": "Neon",
  "author": "Your name",
  "licence": "CC BY 4.0",
  "apps": {
    "browser": [ "chrome", "msedge", "firefox" ]
  }
}
```

- `name` is what the menu shows, up to 60 characters. Without one, it is the name of the folder.
- `author` and `licence` are for people you share the pack with. OpalShell doesn't show them.
- `apps` is only needed to use one image for several apps, or for a name that OpalShell doesn't know. Here `browser.png` is used for three browsers. For a Store app, write the start of its `AppID` from the PowerShell command `Get-StartApps`, up to the `_`.

If a pack doesn't appear in the menu, there is probably a typing mistake in its `pack.json`. The log says where: `%LOCALAPPDATA%\OpalShell\opalshell.log`.

## Sharing a pack

- Share only images that you made, or whose licence allows it. Logos belong to their companies, and Apple's icons to Apple, even when somebody else has redrawn them.
- Send the folder as a ZIP file. To install one, unpack its folder into `%APPDATA%\OpalShell\icons`, then choose it under **Icons**.
- A pack is only images and text. OpalShell never runs anything in it.

## The pack that comes with OpalShell

It is in [`icons/opalshell`](../icons/opalshell). To change or add an icon, edit the SVG files in its `drawings` folder, or in `drawings/dark` for dark themes, and run `.\icons\make.ps1`, which makes the PNG images. It works for your own pack too: `.\icons\make.ps1 -Pack <folder>`.
