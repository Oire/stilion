# Stilion

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="src/Stilion/Icon/stilion-logo-on-dark.svg">
  <img src="src/Stilion/Icon/stilion-logo.svg" width="240" alt="Stilion's logo: a white stylus leaning on a blue square, with a yellow dot where it touches">
</picture>

[![.NET build](https://github.com/Oire/stilion/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Oire/stilion/actions/workflows/dotnet.yml)
[![License: Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)

Stilion is a light, fast code editor for Windows. It is built for everyone who writes code, and it is
designed from the start to work well with a screen reader such as JAWS or NVDA. Everything can be done
from the keyboard, and your screen reader tells you what matters. Sighted people get syntax coloring, a
layout like VS Code's, and VS Code's themes.

Stilion is in early development. **There is nothing to download before version 1**, but you can
[build it yourself](#building-stilion), its installer included, and try it.

## What works today

- Editing files in tabs, with a folder's files in an explorer tree beside them.
- Syntax coloring for many languages, among them C#, C++, JavaScript, Python, PHP, Rust, Kotlin and
  Haskell. You can import more from VS Code extensions.
- Light and dark themes, and Windows' high contrast. Stilion follows Windows, or keeps the theme you pick,
  and imports VS Code themes.
- Find and replace in the open file, with regular expressions if you like.
- [Search in all the files of a folder](#searching-in-a-folders-files), which shows its results as it finds them.
- [Quick Open](#quick-open), which opens a file when you type a few letters of its name, and the
  [command palette](#the-command-palette), which does the same for commands.
- Undo and Redo that say what they changed, through your screen reader.
- `.editorconfig` files, many text encodings, and Windows, Linux and classic Mac line endings.
- Tabs and unsaved changes that come back when you start Stilion again.
- Opening files and folders from the command line, at a line and column if you give them.
- [Choosing which files open in Stilion](#choosing-which-files-stilion-opens), once it's installed.
- Notifications you can come back to, in a panel under the editor. While you use another program, they
  come as Windows notifications.
- An installer you can build, and a check for new versions once a day, which finds none before version 1.
- An interface in English, French, German, Russian, Ukrainian and Hebrew, which is laid out right to left. Stilion
  follows Windows' language, or the one you pick in Settings.

## What is still to come

- Completion, errors and other help from language servers.
- Working on files inside WSL and over SSH.
- A user manual, and version 1 itself: the first installer to download.

The [roadmap](docs/plans/000-master-plan.md) has the details and the order.

## Installing

There is no installer to download yet: the first one comes with version 1. Until then, build Stilion from
its source, as the next section says. You can run that build as it is, or
[build the installer](#building-the-installer) and install it.

The installer:

- installs Stilion for everyone who uses the computer, which needs administrator rights, or for you alone;
- lets you type `stilion` in a terminal, unless you uncheck that;
- adds "Open with Stilion" to File Explorer's menu, if you check that;
- offers on its last page to [choose which files Stilion opens](#choosing-which-files-stilion-opens), and changes none by
  itself;
- is in the same languages as Stilion.

You remove Stilion as any other program, in Windows' Settings. The uninstaller asks whether to remove your
settings too, and keeps them unless you say Yes.

### Updates

Stilion looks for a new version once a day, and tells you in a notification when there is one. Help, Check for
Updates looks at once. A window then shows what is new, in your language, with the buttons Install, Remind Me
Later and Skip This Version. If you choose Install, Stilion downloads the installer, closes, and opens again
with your tabs and unsaved changes once it's done, and tells you whether it was updated. It installs only what is signed with Oire's key.

To turn the daily check off, uncheck "Check for updates every day" in Settings, General. A check downloads a
small file from `stilion.oire.dev`, and tells that server nothing about you, your computer or your version of
Stilion. A build you made yourself checks too. Until version 1 there is nothing there to find, so Check for
Updates says that it couldn't look for them.

## Building Stilion

You need:

- Windows, x64.
- [Git](https://git-scm.com/), and a full clone: the version number comes from the history.
- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), in the version
  [`global.json`](global.json) names.
- GNU gettext on your `PATH`, for the translations: `winget install mlocati.GetText`. The build
  compiles the ones in [`src/Stilion/po`](src/Stilion/po) with its `msgfmt`.

To get the source, build it and start Stilion:

```
git clone https://github.com/Oire/stilion.git
cd stilion
dotnet build Stilion.slnx
dotnet run --project src/Stilion
```

To make one `stilion.exe` you can keep and run on its own, see [Publishing](#publishing).

Stilion searches files with ripgrep, a program of its own. The installer puts it beside Stilion; for a build of
yours, get it once with `./scripts/Get-Ripgrep.ps1`, in PowerShell 7. It downloads the version Stilion is tested with into
`artifacts/tools`, where Stilion finds it. Without it, Stilion uses a ripgrep on your `PATH`, and offers to download one
when there is none. To use another, put its full path in the environment variable `STILION_RG`.

If Stilion is already running, a build you start hands its command line to it and exits. To run a
build apart from it, with its settings and session in a temporary folder, add `--instance`:
`dotnet run --project src/Stilion -- --instance dev`.

## Using Stilion

### Features in detail

- Opens a folder in the explorer, a tree on the left, and follows changes on disk without moving
  your place in it. The explorer renames, makes new files and folders, and sends to the Recycle
  Bin, asking first unless you turn that off. What `.gitignore` and the exclude settings hide isn't
  shown.
- Opens files in tabs. Ctrl+Tab switches to the tab used last, or to the next one, as you choose in
  Settings, and says the file's name. A file another program changes reloads, or asks first when
  you have unsaved changes in it. A notification tells you of one that can't reload, as when it has grown too large.
- Reads and writes UTF-8, with or without a byte order mark, UTF-16, and legacy code pages, which it
  guesses for a file that isn't UTF-8; a file saved unchanged stays byte for byte the same. Mixed
  line endings become LF, and you're told. Binary files ask before they open, and files over the
  coloring limit (5 MB unless you change it) open without coloring.
- Opens files of up to 120 MB. Over 100 MB, it asks first, and says about how long opening takes and how much
  memory it needs. When a file takes more than a second to open, a window shows how far it has come; Escape cancels.
- Colors every language [TextMateSharp](https://github.com/danipen/TextMateSharp) bundles, plus Kotlin, D, Elixir, Erlang, Haskell, Nim, OCaml,
  Scala, TOML and Zig, with the themes VS Code ships. The theme follows Windows: light, dark, or
  high contrast in the system's colors. A VS Code theme file and a VS Code extension's grammars can
  be imported.
- Follows `.editorconfig`: indentation, and on saving, trailing whitespace and the final line
  break. Enter keeps the line's indentation; Tab and Shift+Tab indent and outdent the selected
  lines.
- Finds and replaces plain text or regular expressions in a dialog that stays open, and goes to a
  line.
- Searches the files of the open folder with [ripgrep](https://github.com/BurntSushi/ripgrep), up to 20,000 results.
- Says what Undo and Redo changed, through your screen reader.
- Wraps long lines if you like; line numbers always count the file's own lines.
- Saves files automatically if you turn that on, after a delay or when you leave the editor.
- Never asks to save when you exit: the next start brings back your windows, folders and tabs,
  unsaved changes included, which are backed up every 30 seconds. Closing one window while others
  stay open asks whether to save its changes, since that window won't come back at the next start;
  Alt+F4 on the last window exits as above. If the backups can't be written, exiting asks too.

### Menus and shortcuts

These are the English names. In another interface language, menus and keys have the names that language uses,
such as Strg for Ctrl in German; the keys you press are the same.

A shortcut such as Ctrl+K S is a chord: press Ctrl+K, release, then press S. After Ctrl+K the
status bar, and your screen reader, say the second key is awaited; Escape cancels it.

File menu:

- New: Ctrl+N
- Open: Ctrl+O
- Open Folder: Ctrl+K Ctrl+O
- Open Recent: Ctrl+Shift+R
- New Window: Ctrl+Shift+N
- Save: Ctrl+S
- Save As: Ctrl+Shift+S
- Save All: Ctrl+K S
- Reopen with Encoding, Save with Encoding, and the Line Endings submenu (LF, CRLF, CR): no
  shortcut
- Close Tab: Ctrl+W or Ctrl+F4
- Close Window: Alt+F4
- Settings: Ctrl+Comma
- Exit: no shortcut. It closes every window.

Edit menu:

- Undo: Ctrl+Z
- Redo: Ctrl+Y or Ctrl+Shift+Z
- Cut, Copy, Paste: Ctrl+X, Ctrl+C, Ctrl+V. Paste always pastes plain text.
- Delete: no shortcut of its own; the Delete key deletes in the editor, as always.
- Find: Ctrl+F
- Find Next: F3
- Find Previous: Shift+F3
- Replace: Ctrl+H
- Select All: Ctrl+A

View menu:

- Command Palette: Ctrl+Shift+P
- Explorer: Ctrl+Shift+E
- Wider Side Bar: Ctrl+K Right Arrow
- Narrower Side Bar: Ctrl+K Left Arrow
- Panel: Ctrl+J. It shows or hides the panel under the editor.
- Taller Panel: Ctrl+K Up Arrow
- Shorter Panel: Ctrl+K Down Arrow
- Search: Ctrl+Shift+F. It searches in the files of the open folder.
- Notifications: Ctrl+K N. It shows what Stilion told you, newest first, in the panel. In the list, Enter does
  the first thing a notification offers, and Delete dismisses it.
- Next Pane: F6
- Previous Pane: Shift+F6
- Word Wrap: Alt+Z
- Change Language: Ctrl+K M
- Import Language: no shortcut
- Theme submenu: Follow Windows, each theme, and Import Theme

Go menu:

- Go to File: Ctrl+P. This is Quick Open.
- Go to Line: Ctrl+G
- Next Search Result: F4
- Previous Search Result: Shift+F4

Window menu:

- Next Tab: Ctrl+Tab
- Previous Tab: Ctrl+Shift+Tab
- The open files: Alt+1 to Alt+9

Help menu: Open Settings Folder, Open Log Folder, Check for Updates, and About Stilion, none with a
shortcut. Escape cancels a check for updates that takes long. F1 is kept for the user manual, which comes
later.

The explorer's own commands are on its context menu (Shift+F10 or the Applications key): New File,
New Folder, Reveal in File Explorer, Copy Path, Copy Relative Path, Rename (F2) and Delete (the
Delete key). The editor's context menu holds Undo, Redo, Cut, Copy, Paste, Delete and Select All.

### Searching in a folder's files

Open a folder, then press Ctrl+Shift+F. The Search page of the panel opens, with these fields:

- Search for: the text to find. If you selected text on one line in the editor, it is there already.
- Match case, Whole word and Regular expression: check boxes, off at first. Regular expressions are
  [ripgrep's](#regular-expressions).
- Files to include: leave it empty to search every file.
- Files to exclude: the files to leave out, besides those your settings leave out.

The search starts by itself half a second after you stop typing, once there are two characters to search for. Press
Enter in any field to start it at once. Results come into the Results list as they are found, and nothing moves while
you read them. Your screen reader says how many there are at the end, such as "12 results in 3 files." A search stops
at 20,000 results.

If you'd rather start each search yourself, uncheck "Search as you type" in Settings, Files. A mistake in a regular
expression or a file pattern is shown as you type, and your screen reader says it when you press Enter.

While a search takes long, a bar moves and the page shows how many results there are so far. Your screen reader says that
number after three seconds, then now and then. To stop the search, press Stop, which takes the place of the Search button
after the first second. Searching for something else, clearing the text to search for, or hiding the panel stops it too.

To clear the search, empty the "Search for" field. Half a second later the results are gone, and your screen reader says
"Search cleared." If searches don't start as you type, press Enter in the empty field: the results go, and your screen
reader asks you to type what to search for.

The results are a tree: a file, with its folder and its number of results, then the lines found in it, such as
"var total = 0;, line 12, column 5". Files are in the same order as in the explorer. To jump to a file or a line, type its
first letters.

- On a file, Enter or Right Arrow opens its list of lines.
- On a line, Enter goes to that place in the editor, with the text found selected.
- A file shows up to 1,000 results at first. If it has more, the last item under it says so, such as "Show 1,000 more
  results, 19,000 left". Press Enter on it to add them; you are then on the first new one.
- Ctrl+C copies the whole line you are on or, on a file, its full path.
- F4 goes to the next result and Shift+F4 to the one before, from anywhere in the window, those not shown in the list
  included.
- Escape goes back to the editor.

**File patterns** are separated by commas. A few examples:

- `*.cs` is every C# file. `*.cs, *.md` is every C# and Markdown file, and so is `*.{cs,md}`.
- `src/` is everything in folders called `src`.
- `src/**/*.cs` is the C# files in the `src` folder of the folder you opened, and in the folders inside it.

**What isn't searched:** the files you hide in Settings, Files, which are hidden in the explorer, in searches and in Quick
Open alike; the `.git` folder; binary files; and files over 120 MB, which don't open either. The files `.gitignore` hides
aren't searched either, in a Git repository or not: searches and Quick Open follow it in every folder, as the explorer
does. A file named `.ignore`, written the same way, counts for searches and Quick Open alone.

**Older encodings:** a search reads files as UTF-8, or as UTF-16 when they have a byte order mark. In a file with a legacy
encoding, such as Windows-1251 or Windows-1252, it finds only text in unaccented Latin letters, digits and punctuation: it
doesn't find Russian, Ukrainian or Hebrew words there, nor accented letters, though the editor shows them, and it doesn't say
so. It finds nothing in a UTF-16 file without a byte order mark. To search such files, save them as UTF-8 first, with Save
with Encoding.

**When ripgrep is missing:** if Stilion finds no ripgrep, a notification says so, with the button Download Ripgrep. It
downloads it from ripgrep's page on GitHub, only when you press the button, and Escape cancels the download.

The search reads the files on disk. When one of them is open with changes you haven't saved, the page says that they may
have moved results.

### Quick Open

Press Ctrl+P and type a few letters of a file's name, in their order. `mwin` finds `MainWindow.cs`. Letters of its folders
count too. The best match comes first, and Enter opens it. Before you type, the files you used last are at the top, so
Ctrl+P and Enter go back to the file you were in before.

- `name:12` opens the file at line 12, and `name:12:5` at column 5 of that line.
- `:12` alone goes to line 12 of the file you're in.

Down Arrow goes from the field into the list, where your screen reader reads each file and its folder. Type there to go back
to the field and add to what you typed. When you pause, your screen reader says how many files match. With no folder open,
the list has your open and recent files.

### The command palette

Press Ctrl+Shift+P to find any command by its name, without knowing its menu or its shortcut. Each command is listed with
its menu, its submenu if it is in one, and its shortcut, such as "File: Save As, Ctrl+Shift+S" or "File: Line Endings: LF
(Linux and macOS)". Type a few letters and press Enter to run it.

It lists only what you can do now, from where you are: to find the explorer's own commands, such as Rename, open it
from the explorer. The commands you chose last come first. The keys are the same as in Quick Open.

### The panel and notifications

The panel is the part of the window under the editor. It is hidden at first: Ctrl+J shows and hides it, F6 goes
to it once it's shown, and Escape goes back to the editor. It has two pages, Search and Notifications.

A notification is something you may want to act on later, such as a new version, or a file that couldn't be
saved automatically. Your screen reader says it once, the status bar shows how many there are, and nothing moves
the focus. Ctrl+K N opens the list with the newest one selected. Under the list are buttons for what you can do
about it, then Dismiss and Clear All.

While you use another program, a new notification comes as a Windows notification instead, if Stilion was
installed with its installer. You can turn that off in Settings, General.

### Choosing which files Stilion opens

Settings, File Associations has the kinds of files Stilion can open, such as C# or "Settings and data", in a tree, with
their types under them. Space checks or unchecks a kind with all its types, or one type. A kind is partly checked when
only some of its types are. Beside a type you hear or see a program that can open it now. Type any others in "Other file
types", with spaces between them. Nothing changes until you press OK or Apply, and then only what you changed.

- If no other program opens a type, Stilion does from then on.
- If another program can open it too, Windows asks which one to use the next time you open such a file.
- If Windows is already set to open it in another program, only Windows' settings can change that, and Stilion says so. The
  button "Windows' Default Apps..." opens them.

Unchecking a type takes away only what Stilion added, as uninstalling does. This works only in a Stilion installed with
its installer.

### The command line

```
stilion <folder>
stilion <file>[:line[:column]]
stilion --file-associations
stilion --version
```

A folder brings forward the window that already has it, or opens in an empty window or a new
one. A file opens in the window that has it open or whose folder holds it, or else in the last
active window, at the line and column given, counted from 1. Relative paths resolve against the folder
you typed the command in. `--file-associations` opens Settings where you
[choose which files Stilion opens](#choosing-which-files-stilion-opens).
If Stilion is already running, the new copy hands its command line to it and exits. The command doesn't wait
for you to close the file.

The installer puts `stilion` on your `PATH`, for cmd.exe, PowerShell and Git Bash. Without it, run
`artifacts/publish/stilion.exe` after publishing (see [Publishing](#publishing)), or
`dotnet run --project src/Stilion -- <folder>` from a build.

### Where Stilion keeps its files

- Settings, and the themes and grammars you import: `%APPDATA%\Oire\Stilion`, which roams with your
  Windows account. Help, Open Settings Folder opens it.
- Logs, a file a day, the last 14 kept, and the last update's: `%LOCALAPPDATA%\Oire\Stilion\logs`. Help,
  Open Log Folder opens it.
- The session and the backups of unsaved tabs: `%LOCALAPPDATA%\Oire\Stilion\session`, which stays
  on this computer.
- An update it is about to install, and when it last looked for one: `%LOCALAPPDATA%\Oire\Stilion\updates`.
- ripgrep, if you had Stilion download it: `%LOCALAPPDATA%\Oire\Stilion\tools`.

### Regular expressions

Stilion has two kinds, which are nearly the same.

The Find and Replace dialog (Ctrl+F, Ctrl+H) searches the open file's text with .NET's regular
expressions ([the syntax](https://learn.microsoft.com/dotnet/standard/base-types/regular-expression-language-quick-reference)),
`^` and `$` matching at each line's start and end. A replacement takes `$1` and `${name}` for the
match's groups and `$$` for a dollar sign. A search that runs longer than a second is stopped.

The Search page (Ctrl+Shift+F) has ripgrep's regular expressions
([the syntax](https://docs.rs/regex/latest/regex/#syntax)). Most of what you know from .NET works there too, but
lookahead, lookbehind and backreferences such as `\1` don't. An expression finds text on one line at a time. When there is a
mistake in it, the page shows what ripgrep says is wrong, in English.

## Working on the code

Besides what [Building Stilion](#building-stilion) lists, you need:

- PowerShell 7, for the scripts in `scripts`.
- To publish or measure: Visual Studio or the Visual Studio Build Tools with the C++ desktop
  workload, since Native AOT links the executable with the C++ linker.

### Testing

```
./scripts/Get-Ripgrep.ps1
./scripts/Test-App.ps1
dotnet test --project tests/Stilion.Engine.Tests
dotnet format Stilion.slnx --verify-no-changes
./scripts/Check-Catalogs.ps1
```

`Get-Ripgrep.ps1` is needed once, and again when the version in `src/Stilion/Tools/tools.json` changes: the tests
that search fail without it.

Many of the app's tests open windows and some use the clipboard, so `Test-App.ps1` runs them on hidden
desktops with a clipboard of their own, where they don't disturb you. Don't run them with `dotnet test` unless
you can spare your screen: the windows then open in front of you, and the clipboard is yours. The Engine's
tests need no window and run on Linux too. When a test fails, the script shows its name, its message and its stack.

CI runs the same checks, in the same way, on every push to `master` and every pull request to it, and the Engine's
tests on Linux as well. A change to documents alone skips them. The check named `passed` says whether all of them were green.

### Translations

The interface is translated with gettext, one catalog for each language in `src/Stilion/po`, such as
`de.po`, made from the template `Stilion.pot`. After you add or change a string, bring the template and every
catalog up to date with the code:

```
dotnet build src/Stilion -t:WxKitUpdateCatalogs
```

Then translate what is new or marked fuzzy, take the `fuzzy` marks off, and run
`./scripts/Check-Catalogs.ps1`. It fails when the template is out of date, or when a catalog lacks a
translation. To add a language, make its catalog from `src/Stilion`, for example for Polish:
`msginit --input=po/Stilion.pot --output-file=po/pl.po --locale=pl --no-translator`. The installer needs the
language too: see [`docs/architecture/localization.md`](docs/architecture/localization.md). WxKit's
[translating guide](https://github.com/trypsynth/wxkit/blob/master/docs/translating.md) has the details.

The words to use are in [`docs/glossaries`](docs/glossaries), a file for each language: `en.json` for the English
itself, with the words it avoids, and `base.json` for what is never translated. To check one catalog as you translate, without building
Stilion again:

```
./scripts/Check-Catalogs.ps1 -Language de
./scripts/Test-App.ps1 -Language de -NoBuild
```

The first finds missing translations and lost placeholders or mnemonics, the letters after `&`; the second,
two items of a menu or a window with the same letter.

### Publishing

```
./scripts/Test-Publish.ps1
```

This publishes `stilion.exe` as one Native AOT executable to `artifacts/publish`, fails on any trim,
AOT or linker warning or on any file beside the executable but its symbols, and then runs the
executable with `--smoke` from an empty folder: it tokenizes a sample, opens the main window with
C# and Kotlin samples in tabs, reads their colors back, checks each editor's accessible name, and
closes without touching your settings or session.

### Building the installer

```
./installer/Build-Installer.ps1
```

This publishes Stilion as above, then puts the installer in `installer/Output`. It needs
[Inno Setup 6](https://jrsoftware.org/isinfo.php), 6.5 or later (`winget install --id JRSoftware.InnoSetup --exact`),
and stops when you have changes that aren't committed, unless you add `-AllowDirty`. The installer you
build isn't signed, so Windows says that its publisher is unknown. The
[installer's own README](installer/README.md) says the rest: what it installs, silent installs, and how to
test it.

### Measuring startup, coloring and search

```
./scripts/Measure-Performance.ps1
```

This publishes as above, then measures the published build against the budgets. Startup first: the
executable is started 10 times until its window appears, with an empty session (budget 300 ms, the
first run cold), with a session of several tabs and a folder to restore, and as a second copy
handing a file to the one running; each copy runs apart from the Stilion in use, with its settings
and session in a temporary folder. Then coloring: the published build runs with
`--measure-coloring` on a 5,000-line sample in each language, against the lines in view colored
within 300 ms of opening and a keystroke colored in under 16 ms at the 95th percentile. Search comes
last: the published build runs with `--measure-search`, which searches a sample project of 10,000 files
in the temporary folder, against the first result within 200 ms. The numbers go to
`artifacts/startup.json`, `artifacts/measurements.json` and `artifacts/search.json`. It takes about ten
minutes, with windows opening, closing and taking the focus. Add `-NoPublish` to measure the build
already in `artifacts/publish`, or `-StartupOnly` to skip coloring and search. The numbers depend on
the machine, so CI doesn't run it; those so far are in [`docs/measurements.md`](docs/measurements.md).

## Contributing

Bug reports, ideas and pull requests are welcome.

- [Report a bug or suggest a feature](https://github.com/Oire/stilion/issues). Say which screen reader you
  use, if you use one.
- Read Oire's [contributing guide](https://github.com/Oire/.github/blob/master/CONTRIBUTING.md) and
  [code of conduct](https://github.com/Oire/.github/blob/master/CODE_OF_CONDUCT.md). Accessibility is a
  requirement for every change.
- Read [this repository's conventions](CLAUDE.md) before changing code. They cover accessibility, code
  style and tests.
- Found a security problem? Don't open an issue: follow Oire's
  [security policy](https://github.com/Oire/.github/blob/master/SECURITY.md).

## License

Stilion is licensed under the [Apache License 2.0](LICENSE). The licenses of the components it includes
are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
