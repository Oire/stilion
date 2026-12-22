# Punctum

Punctum is a light, fast, accessible code editor for Windows, designed with screen reader users
(JAWS, NVDA) in mind and meant to be just as good for everyone else: syntax coloring, a VS Code-like
layout and VS Code themes, with every part of it working as well from the keyboard and with a screen
reader. It is in early development: it edits files in local folders today, and language servers, a
search pane, WSL and SSH come later (see `docs/plans/000-master-plan.md`).

## What it does

- Opens a folder in the explorer, a tree on the left, and follows changes on disk without moving
  your place in it. The explorer renames, makes new files and folders, and sends to the Recycle
  Bin, asking first unless you turn that off. What `.gitignore` and the exclude settings hide isn't
  shown.
- Opens files in tabs. Ctrl+Tab switches to the tab used last, or to the next one, as you choose in
  Settings, and says the file's name. A file another program changes reloads, or asks first when
  you have unsaved changes in it.
- Reads and writes UTF-8, with or without a byte order mark, UTF-16, and legacy code pages, which it
  guesses for a file that isn't UTF-8; a file saved unchanged stays byte for byte the same. Mixed
  line endings become LF, and you're told. Binary files ask before they open; files over the
  coloring limit (5 MB unless you change it) open without coloring, and files over 100 MB don't
  open.
- Colors every language TextMateSharp bundles, plus Kotlin, D, Elixir, Erlang, Haskell, Nim, OCaml,
  Scala, TOML and Zig, with the themes VS Code ships. The theme follows Windows: light, dark, or
  high contrast in the system's colors. A VS Code theme file and a VS Code extension's grammars can
  be imported.
- Follows `.editorconfig`: indentation, and on saving, trailing whitespace and the final line
  break. Enter keeps the line's indentation; Tab and Shift+Tab indent and outdent the selected
  lines.
- Finds and replaces plain text or regular expressions in a dialog that stays open, and goes to a
  line.
- Says what Undo and Redo changed, through your screen reader.
- Wraps long lines if you like; line numbers always count the file's own lines.
- Saves files automatically if you turn that on, after a delay or when you leave the editor.
- Never asks to save when you exit: the next start brings back your windows, folders and tabs,
  unsaved changes included, which are backed up every 30 seconds. Closing one window while others
  stay open asks whether to save its changes, since that window won't come back at the next start;
  Alt+F4 on the last window exits as above. If the backups can't be written, exiting asks too.

## Menus and shortcuts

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
- Close Tab: Ctrl+W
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
- Go to Line: Ctrl+G
- Select All: Ctrl+A

View menu:

- Explorer: Ctrl+Shift+E
- Wider Side Bar: Ctrl+K Right Arrow
- Narrower Side Bar: Ctrl+K Left Arrow
- Next Pane: F6
- Previous Pane: Shift+F6
- Word Wrap: Alt+Z
- Change Language: Ctrl+K M
- Import Language: no shortcut
- Theme submenu: Follow Windows, each theme, and Import Theme

Window menu:

- Next Tab: Ctrl+Tab
- Previous Tab: Ctrl+Shift+Tab
- The open files: Alt+1 to Alt+9

Help menu: Open Settings Folder, Open Log Folder, and About Punctum. F1 is kept for the user manual,
which comes later.

The explorer's own commands are on its context menu (Shift+F10 or the Applications key): New File,
New Folder, Reveal in File Explorer, Copy Path, Copy Relative Path, Rename (F2) and Delete (the
Delete key). The editor's context menu holds Undo, Redo, Cut, Copy, Paste, Delete and Select All.

## The command line

```
punctum <folder>
punctum <file>[:line[:column]]
```

A folder brings forward the window that already has it, or opens in an empty window or a new
one. A file opens in the window that has it open or whose folder holds it, or else in the last
active window, at the line and column given, counted from 1. Relative paths resolve against the folder you typed the command in.
If Punctum is already running, the new copy hands its command line to it and exits. Until the
installer puts `punctum` on your `PATH`, run `artifacts/publish/punctum.exe` after publishing (see
below), or `dotnet run --project src/Punctum -- <folder>` from a build.

## Where Punctum keeps its files

- Settings, and the themes and grammars you import: `%APPDATA%\Oire\Punctum`, which roams with your
  Windows account. Help, Open Settings Folder opens it.
- Logs, a file a day, the last 14 kept: `%LOCALAPPDATA%\Oire\Punctum\logs`. Help, Open Log Folder
  opens it.
- The session and the backups of unsaved tabs: `%LOCALAPPDATA%\Oire\Punctum\session`, which stays
  on this computer.

## What you need

- Windows x64.
- The .NET SDK named in `global.json`.
- PowerShell 7 for the scripts in `scripts`.
- To publish or measure: Visual Studio or the Visual Studio Build Tools with the C++ desktop
  workload, since Native AOT links the executable with the C++ linker.

## Building and running

```
dotnet build Punctum.slnx
dotnet run --project src/Punctum
```

If Punctum is already running, a build you start hands its command line to it and exits. To run a
build apart from it, with its settings and session in a temporary folder, add `--instance`:
`dotnet run --project src/Punctum -- --instance dev`.

## Regular expressions in Find and Replace

The Find and Replace dialog (Ctrl+F, Ctrl+H) searches the open file's text with .NET's regular
expressions ([the syntax](https://learn.microsoft.com/dotnet/standard/base-types/regular-expression-language-quick-reference)),
`^` and `$` matching at each line's start and end. A replacement takes `$1` and `${name}` for the
match's groups and `$$` for a dollar sign. A search that runs longer than a second is stopped.
Find in files, which comes later, will search the files on disk with ripgrep, whose syntax differs
from .NET's in a few details.

## Testing

```
./scripts/Test-App.ps1
dotnet test --project tests/Punctum.Engine.Tests
dotnet format Punctum.slnx --verify-no-changes
```

Many of the app's tests open windows, so `Test-App.ps1` runs them on hidden desktops, where they don't
disturb you. Some use the clipboard, and put back
what it held afterwards, though not a picture copied as a metafile. The Engine's tests need no window and
run on Linux too. CI runs the same checks on every push to `master` and every pull request to it,
and the Engine's tests on Linux as well.

## Publishing

```
./scripts/Test-Publish.ps1
```

This publishes `punctum.exe` as one Native AOT executable to `artifacts/publish`, fails on any trim,
AOT or linker warning or on any file beside the executable but its symbols, and then runs the
executable with `--smoke` from an empty folder: it tokenizes a sample, opens the main window with
C# and Kotlin samples in tabs, reads their colors back, checks each editor's accessible name, and
closes without touching your settings or session.

## Measuring startup and coloring

```
./scripts/Measure-Performance.ps1
```

This publishes as above, then measures the published build against the budgets. Startup first: the
executable is started 10 times until its window appears, with an empty session (budget 300 ms, the
first run cold), with a session of several tabs and a folder to restore, and as a second copy
handing a file to the one running; each copy runs apart from the Punctum in use, with its settings
and session in a temporary folder. Then coloring: the published build runs with
`--measure-coloring` on a 5,000-line sample in each language, against the lines in view colored
within 300 ms of opening and a keystroke colored in under 16 ms at the 95th percentile. The numbers
go to `artifacts/startup.json` and `artifacts/measurements.json`. It takes about ten minutes, with
windows opening, closing and taking the focus. Add `-NoPublish` to measure the build already in
`artifacts/publish`, or `-StartupOnly` to skip coloring. The numbers depend on the machine, so CI
doesn't run it.

## License

Punctum is licensed under the Apache License 2.0; see `LICENSE`.
