# Punctum

Punctum is a light, fast, accessible code editor for Windows, designed with screen reader users
(JAWS, NVDA) in mind and meant to be just as good for everyone else: syntax coloring, a VS Code-like
layout and VS Code themes, with every part of it working as well from the keyboard and with a screen
reader. It is in early development and not usable yet; the current work is a spike that proves the
syntax coloring design. Its results and verdict are in `docs/spikes/coloring.md`.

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

For now the app is the spike's window: one editor that colors C#, PHP, C++ and JavaScript files.

- File, Open (Ctrl+O) opens a file.
- View, Dark Theme (Ctrl+Shift+D) switches between the Light+ and Dark+ themes.
- View, Coloring (Ctrl+Shift+C) turns coloring off and on.
- The status bar says which line the insertion point is on and how many lines the file has, such
  as "Line 12 of 300.", whenever either changes. After that, it names the theme and says how long
  coloring took when a file opens or the theme or coloring is switched.

## Regular expressions in Find and Replace

The Find and Replace dialog (Ctrl+F, Ctrl+H) searches the open file's text with .NET's regular
expressions ([the syntax](https://learn.microsoft.com/dotnet/standard/base-types/regular-expression-language-quick-reference)),
`^` and `$` matching at each line's start and end. A replacement takes `$1` and `${name}` for the
match's groups and `$$` for a dollar sign. A search that runs longer than a second is stopped.
Find in files, which comes later, will search the files on disk with ripgrep, whose syntax differs
from .NET's in a few details.

## Testing

```
dotnet test --project tests/Punctum.Tests
dotnet test --project tests/Punctum.Engine.Tests
dotnet format Punctum.slnx --verify-no-changes
```

Many of the app's tests open windows on the desktop, briefly. The Engine's tests need no window and
run on Linux too. CI runs the same checks on every push to `master` and every pull request to it,
and the Engine's tests on Linux as well.

## Publishing

```
./scripts/Test-Publish.ps1
```

This publishes `punctum.exe` as one Native AOT executable to `artifacts/publish`, fails on any trim,
AOT or linker warning or on any file beside the executable but its symbols, and then runs the
executable with `--smoke` from an empty folder: it tokenizes a sample, colors it in a real window
and reads a color back.

## Measuring coloring

```
./scripts/Measure-Coloring.ps1
```

This publishes as above, runs the published build with `--measure-coloring` on a 5,000-line sample
in each language, writes the numbers to `artifacts/measurements.json`, and prints them against the
budgets: the lines in view colored within 300 ms of opening, and a keystroke colored in under 16 ms
at the 95th percentile. It takes about ten minutes, with a window opening and closing. Add
`-NoPublish` to measure the build already in `artifacts/publish`. The numbers depend on the machine,
so CI doesn't run it.

## License

Punctum is licensed under the Apache License 2.0; see `LICENSE`.
