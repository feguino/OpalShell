# Translating OpalShell

You don't need to write code to translate OpalShell. Each language is one text file.

## How it works

- Languages that come with OpalShell are in `languages/`, named by language code: `en.json`, `es.json`, `fr.json`. A region is added only when it matters, as in `pt-BR.json`.
- To try your own file without building OpalShell, put it in `%APPDATA%\OpalShell\languages`. It replaces the one with the same name that comes with OpalShell.
- OpalShell follows Windows' language unless you choose another one, under **Language** in the right-click menu or in Settings. A file such as `es.json` is used for every region, for example Mexico.
- English is the source. Any text missing from a translation appears in English, so a partial translation is still useful.
- Dates and times follow the region chosen in Windows, not the language.
- A language file is only text. OpalShell never runs anything in it.

## The file

```json
{
  "language": "Français",
  "menu.pin": "Épingler au Dock",
  "dock.openWith": "Ouvrir avec {0}",
  "settings.theme": "_Thème"
}
```

- `language` is the language's name in that language, as people will see it in the menu.
- Translate only the text on the right. The names on the left must stay the same.
- Keep placeholders such as `{0}`. OpalShell replaces them with a name or number. You may move them within the sentence.
- `_` goes before the letter that is underlined while Alt is held, to reach that setting from the keyboard. Where the English has one, put one before any letter of yours. Use each letter only once in the file. If your language doesn't use Latin letters, you can add one at the end: `テーマ(_T)`.
- `\n` starts a new line. Keep them where they are.
- Save the file as UTF-8.

## Adding a language

1. Check the open issues and pull requests for your language, then open an issue to say you are working on it.
2. Copy `languages/en.json` and name the copy after your language code. It is also in the `languages` folder beside `OpalShell.exe`.
3. Translate it, put it in `%APPDATA%\OpalShell\languages`, and choose it under **Language**. After an edit, choose it again to see the change. If a text stays in English, the log says why: `%LOCALAPPDATA%\OpalShell\opalshell.log`.
4. Put the file in `languages/` and run `.\dev.ps1 check`. It reports unknown names, missing placeholders and letters that are used twice.
5. The installer has its own few texts. In `installer/opalshell.iss`, add your language under `[Languages]` if [Inno Setup has it](https://jrsoftware.org/files/istrans/), and translate the lines under `[CustomMessages]`. This step is optional.
6. Open a pull request, and say whether you speak the language fluently.

| Language | File | Checked by a fluent speaker |
|---|---|---|
| Spanish | `es.json` | Not yet |
| French | `fr.json` | Not yet |

If you speak one of these, please read it through and tell us what sounds wrong.

## Writing well

- Use the words Windows uses in your language, for example for "pin", "window" and "minimise".
- Keep menu items short, and say what happens when you choose them.
- Write naturally instead of word for word.
- Don't translate names: OpalShell, Dock, Opal, Pearl, Onyx and Windows.
- Choose a formal or informal tone and keep it throughout. Spanish uses "tú" and French uses "vous".
- Where a text comes in two forms, for one and for several, the second one has to suit every other number. "Open windows: {1}" always works.
- If you use machine translation, have a fluent speaker check every line.

## Languages written from right to left

For languages such as Arabic and Hebrew, OpalShell turns its windows round by itself: the first icon, app and menu bar item are at the right. Write "right" where the English says "left" when it is about the order of things, as in `settings.bar.items` and `settings.bar.items.note`. `settings.bar.left` and `settings.bar.right` are the exception: they are about the direction itself, and OpalShell swaps them when needed.

## For developers

- Don't write visible text in the code. Add it to `en.json` with a clear name, such as `menu.pin`, and use `Words.Of("menu.pin")`, or `{local:Word settings.theme}` in the Settings window. Tests fail on names that don't exist, names that aren't used, and text in menus or in the Settings window's XAML.
- Don't build a sentence from pieces, because word order differs between languages. Use one text with placeholders.
- Leave room for text about 40% longer than the English. Measure the text instead of giving a button a fixed width.
- Place things with the layouts in `OpalShell.Core`, which know about right-to-left languages.
- Log messages stay in English.
