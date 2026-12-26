# Translating OpalShell

> **Not available yet.** OpalShell is in English only, and its text is still inside the code. This guide describes the planned design, so please don't start a translation yet. Progress is in [phase 4 of the roadmap](ROADMAP.md#phase-4-languages).

You won't need to write code to translate OpalShell. Each language will be one text file.

## How it will work

- Languages that come with OpalShell will be in `languages/`, named by language code: `en.json`, `fr.json`, `es.json`, `pt-BR.json`.
- To try your own file without building OpalShell, put it in `%APPDATA%\OpalShell\languages`.
- OpalShell will follow Windows' language unless you choose another one.
- English is the source. Any text missing from a translation will appear in English, so a partial translation is still useful.

## The file

```json
{
  "language": "Français",
  "menu.pin": "Épingler au Dock",
  "menu.quit": "Quitter {0}",
  "preview.minimised": "Réduite"
}
```

- `language` is the language's name in that language, as people will see it in the menu.
- Translate only the text on the right. The names on the left must stay the same.
- Keep placeholders such as `{0}`. OpalShell replaces them with a name or number. You may move them within the sentence.
- Save the file as UTF-8.

## Adding a language

1. Check the open issues and pull requests for your language, then open an issue to say you are working on it.
2. Copy `languages/en.json` and name the copy after your language code.
3. Translate it, then try it in OpalShell.
4. Run `.\dev.ps1 check`. It will report unknown names and missing placeholders.
5. Open a pull request, and say whether you speak the language fluently.

## Writing well

- Use the words Windows uses in your language, for example for "pin", "window" and "minimise".
- Keep menu items short, and say what happens when you choose them.
- Write naturally instead of word for word.
- Don't translate names: OpalShell, Opal, Pearl and Windows.
- Choose a formal or informal tone and keep it throughout.
- If you use machine translation, have a fluent speaker check every line.

## For developers

Once this is built:

- Don't write visible text in the code. Add it to `en.json` with a clear name, such as `menu.pin`.
- Don't build a sentence from pieces, because word order differs between languages. Use one text with placeholders.
- Leave room for text about 40% longer than the English.
- Log messages stay in English.
