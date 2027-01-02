# Localization

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

The interface is in English, French, German, Russian, Ukrainian and Hebrew. English is what the strings are
written in; each other language has a gettext catalog.

## The catalogs

- **WxKit's own layout**, `src/Stilion/po`: `<language>.po` for each language and the template,
  `Stilion.pot`. WxKit's build compiles them with msgfmt and embeds each as
  `locale/<language>/Stilion.mo` in `stilion.exe`. A catalog problem (WXKIT1001 to WXKIT1005) or a missing
  msgfmt is a build error.
- **The gettext domain** is `App.Name` (`Stilion`); the project sets `WxKitTranslationDomain` to its
  `Product`, the same name, because WxKit's default is the assembly name, `stilion`.
- **Settings, General, Interface language** lists English and every embedded catalog (`InterfaceLanguages`),
  each in its own name. A new language applies at the next start, before any window is made.
- **A new language** needs its catalog; `docs/glossaries/<code>.json`; `installer/Languages/Custom.<code>.isl`, in
  UTF-8 with a byte order mark, with its line in `[Languages]` of `installer/stilion.iss`; and, for a release,
  `changelogs/<version>/<code>.md`. `InstallerScriptTests` fail without the installer's part.
- **A change to a string changes every catalog, in the same task**: `dotnet build src/Stilion
  -t:WxKitUpdateCatalogs` updates the template and merges it into the catalogs; then translate what is new or
  marked fuzzy, by the glossaries. `./scripts/Check-Catalogs.ps1`, in CI too, refuses a template out of date with
  the code, and a missing, fuzzy or empty entry, which the build would leave in English without a word.
- **Translators see only the template and the code.** A `// TRANSLATORS:` comment just above the call says what
  each placeholder is and what isn't plain from the English. The extractor takes any comment just above a call,
  so one meant for developers goes elsewhere.
- **What wxWidgets writes itself** (OK, Apply, the About box's title) is marked in `StockLabels`: it has no
  Hebrew catalog, and takes Stilion's translation first in every language. What Windows writes, such as the
  file dialogs' buttons, stays in Windows' language. File dialogs' kinds of file go through `FileFilter`, so
  catalogs hold no patterns.

## The glossaries

`docs/glossaries/<language>.json` holds each language's fixed terms, where each comes from, and the
maintainer's own choices, marked "The owner's choice", which nothing overrides. `en.json` is the English's own,
with the words it avoids; `base.json` lists what is never translated. A new term goes into every one of them
before it is translated.

## Letters

Every menu, window and question gives each label a letter of its own, in every language. `MnemonicTests` checks
it over `WindowCatalog`, with the side bar and the panel shown, since their controls share Alt with the menu
bar. A question's buttons come from `QuestionButtons`, which has every question's. A letter must be typed on the
language's usual keyboard without a dead key or AltGr.
A label that is also in a dialog may need another letter on a page of the panel, which shares Alt with the menu bar while a
dialog doesn't: mark it again with `_p`, in a context named after the page, as "search page".
`LabelFitTests` checks that no label is cut off at the size a dialog opens with, nor a text of the status bar, whose
fields are as wide as the longest texts expected in the language (`MainWindow.WidthOf`).

## Names of keys

A key has the name its language's keyboards have: Strg and Umschalt in German, Maj in French, and the English
names in Russian, Ukrainian and Hebrew (the maintainer's decision).

- The code always writes a shortcut in English ("Ctrl+Shift+N"). `KeyNames.Show` names its keys for menus,
  announcements and sentences. A string never names a key itself: it has a placeholder for the shortcut.
- wxWidgets makes a menu item's accelerator of the text after the tab, taking a key's English name or its
  translation in the context "keyboard key", from Stilion's catalog first. `KeyNames` uses the same context and
  names, so what the menu shows is what wxWidgets reads. It also writes the item's shortcut again itself, with its
  own catalog's names for any key Stilion's doesn't have, such as "Majuscule" in French. A name marked in another context would leave every
  shortcut with that key dead in the languages that translate it.
- `KeyNamesTests` press every command's shortcut in every language.

## Right to left

In Hebrew, `InterfaceLanguages.Apply` has the windows laid out right to left: the menus, the side bar, the panel,
the tabs, the status bar and every dialog.

- **The editor, and the fields that hold code, a file's name, a programming language's, types of file, patterns or a
  position, stay left to right.** They are made through `TextDirection.MakeLeftToRight`: an edit control keeps the direction it's made in, whatever
  wxWidgets says after.
- **Names begin and end with punctuation**, and in right-to-left text that punctuation goes to the wrong side:
  `.gitignore` shows as "gitignore." and `C#` as "#C". There are two ways to prevent it:
  - **A control that lists names reads left to right** (`TextDirection.ReadLeftToRight`), its text still at the
    right edge: the explorer's tree, the search results, Quick Open's files, the tabs, the list of languages, the
    themes in Settings, the tree of File Associations. Nothing is added to the names, so type-ahead, a filter over the list, and a screen reader
    have the names alone. Prefer this.
  - **Elsewhere, a LEFT-TO-RIGHT MARK** (U+200E, invisible) at the end that needs one (`RightToLeftText`):
    messages, the title, the status bar, menus, notifications. Everything put in a string's placeholder has it
    already, through `Translation`; a name shown alone goes through `RightToLeftText.Show`, and several with commas
    between them through `RightToLeftText.Join`.
- **A mark is only for the eye.** It never goes into a file's name, a path, the clipboard, the editor or a list
  with type-ahead, and `CompositeAnnouncer` and `AccessibleNamer` take it out of what is said. In a menu, a name
  that starts with a mark has its first character as its mnemonic (`MenuText.Named`), so the same key still takes
  it. A shortcut that ends with punctuation, "Ctrl+,", has a mark too, which wxWidgets can't read, so the window's
  own accelerators take it (`AppCommand.IsShortcutMarked`).
- In a left-to-right interface all of this gives the text back as it is.
