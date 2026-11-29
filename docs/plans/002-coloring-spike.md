# Phase 0: coloring spike

## Overview

Syntax coloring is mandatory in v1, and it's the part most likely to break the design. This phase
builds the coloring pipeline for real, tested and in the shape the editor will use it, inside a
minimal window, and measures it. Nothing else of the editor is built yet.

The pipeline: a `TextCtrl` with `MultiLine | Rich2` (the Windows RichEdit control) shows the text;
TextMateSharp tokenizes it line by line with VS Code's grammars and themes; the colors are applied
through RichEdit's Text Object Model (TOM) so they stay out of the undo history, don't mark the text
modified, don't move the selection, and raise no change events. WxKit's `TextCtrl` has no styling
API at all, so TOM isn't an optimization here, it's the only way to color the control.

The phase ends with a verdict, written in `docs/spikes/coloring.md`:

- **TextMate or tree-sitter**: does TextMateSharp work inside a Native AOT executable?
- **RichEdit or Scintilla**: is TOM coloring fast and clean enough, and does JAWS read the control
  normally while coloring runs? If not, the fallback is WxKit's `StyledTextCtrl` (Scintilla), which
  WxKit already binds, with screen reader work of its own.

See `docs/plans/001-v1-roadmap.md` for the whole design. This phase also creates the repository's
skeleton (solution, conventions, tests, CI) that every later phase builds on.

## Done when

- [ ] the Native AOT build is one executable, published with no warnings, and its `--smoke` run
  exits 0 after tokenizing and coloring a sample in a real window
- [ ] opening a 5,000-line C#, PHP, C++ or JavaScript file shows the visible lines colored with the
  Light+ or Dark+ theme, and scrolling colors the newly visible lines
- [ ] typing re-colors only what changed: opening a `/*` comment colors the following visible lines
  as comment, closing it restores them
- [ ] tests prove coloring leaves the text, the modified flag, the undo history and the selection
  unchanged, and raises no `TextChanged`
- [ ] `--measure-coloring` writes timings for each sample language from the AOT build, and
  `docs/spikes/coloring.md` records them against the budgets: visible lines colored within 300 ms
  of opening; keystroke to colored text under 16 ms at the 95th percentile, at the start, middle and
  end of a 5,000-line file
- [ ] `docs/spikes/coloring.md` gives the verdict for TextMate or tree-sitter, and the measured part
  of the RichEdit or Scintilla verdict, with the JAWS and NVDA section ready for the manual check
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build OireEditor.slnx`
- test: `dotnet test --project tests/OireEditor.Tests -- --filter-not-trait "Category=Performance"`
- format check: `dotnet format OireEditor.slnx --verify-no-changes`
- AOT publish and smoke run (from Task 3): `./scripts/Test-Aot.ps1`
- measurements (from Task 8, not in CI): `./scripts/Measure-Coloring.ps1`

## Context

### Reference repositories

- **Ondine** (`github.com/Oire/ondine`, locally `C:\repos\Oire\ondine`): the conventions to copy.
  Its `CLAUDE.md` holds the rules; `.editorconfig`, `.gitattributes`, `global.json`,
  `GitVersion.yml`, `Ondine.slnx`, `src/Ondine/Ondine.csproj`, `tests/Ondine.Tests/` (custom
  `Program.cs`, `Gui.cs`, `xunit.runner.json`) and `.github/workflows/dotnet.yml` are the files to
  copy and adapt. `src/Ondine/Utils/Constants/App.cs` shows the `App` constants class.
- **WxKit** (`github.com/trypsynth/wxkit`, locally `C:\repos\Oire\wxkit`):
  `samples/csharp/Editor/EditorFrame.cs` shows a `TextCtrl` editor with menus;
  `tests/WxKit.Tests/Gui.cs` and `Program.cs` are the GUI-thread test harness;
  `scripts/test-aot.ps1` publishes and runs samples with `--smoke`;
  `docs/design/building-and-packaging.md` explains Native AOT and static linking.

### WxKit facts the tasks rely on

- `Window.NativeHandle` (`src/WxKit/Window.cs`) is the HWND on Windows, valid until the window is
  destroyed.
- `new TextCtrl(parent, value, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 |
  TextCtrlStyle.ProcessTab | TextCtrlStyle.DontWrap | TextCtrlStyle.HorizontalScrollBar)`.
- A Rich2 control on Windows counts a line break as one character, as `Value` does, so positions
  in the control and in `Value` agree (comment in `EditorFrame.cs`).
- WxKit 0.2 positions are `int`: `InsertionPoint`, `LastPosition`, `LineCount`, `GetLineLength`,
  `GetLineText`, `PositionFromColumnAndLine`, `TryGetColumnAndLine`, `HitTest(Point, out int)`,
  `SetSelection`, `SelectionStart`, `SelectionLength`, `IsModified`, `CanUndo`,
  `EmptyUndoBuffer`, `WriteText`, `Replace`, `ChangeValue`.
- Events are C# events: `TextChanged`, `KeyDown`, `CharTyped`, `SizeChanged`, `MouseWheel`, `Idle`
  on `Window`. `TextCtrl` has no scroll events and no first-visible-line API; use the HWND.
- `Window.Freeze()`, `Thaw()`, `IsFrozen`.
- Every WxKit call happens on the GUI thread; other threads go through `Application.Post`.
- Native AOT: `<PublishAot>true</PublishAot>` and a runtime identifier. WxKit links statically under
  AOT and ships nothing beside the executable. Publishing needs Visual Studio or the Build Tools
  with C++; if `vswhere.exe` isn't found, add `%ProgramFiles(x86)%\Microsoft Visual
  Studio\Installer` to PATH.
- `AccessibilityInfo.Of(window)` returns role, name and state as MSAA reports them.

### Packages (pinned exact, never floating)

- `WxKit` 0.2.0-preview.1 (0.2 is where WxKit is heading; its positions are `int`).
- `TextMateSharp` 2.0.5 and `TextMateSharp.Grammars` 2.0.5. If 2.0.5 fails under AOT, try
  3.0.0-preview.1 before calling it a failure.
- `StaticLink.libonigwrap` 1.0.11.3: static Oniguruma libraries for Native AOT, so the regex engine
  TextMate grammars need is linked into the executable. Check that its Onigwrap version matches
  what TextMateSharp depends on.
- `GitVersion.MsBuild`, `Microsoft.CodeAnalysis.NetAnalyzers`, `xunit.v3`, `AwesomeAssertions`,
  `coverlet.collector`: the same versions as Ondine.

### Decisions already made (do not revisit)

- Names: solution `OireEditor.slnx`, project `src/OireEditor`, namespace `Oire.OireEditor`,
  assembly `oire-editor`, test project `tests/OireEditor.Tests`. It's a working name; Phase 6
  renames it.
- Only the App and Tests projects exist in this phase. Engine and Agent come with the phases that
  need them.
- The app targets `net10.0-windows10.0.19041.0`, `win-x64`, with `PublishAot` true from the start.
- Colors go on through TOM ranges, never through selection plus `EM_SETCHARFORMAT`: moving the
  selection makes screen readers announce it.
- Coloring code doesn't reference WxKit except where it touches the control (`Coloring/Tom` and the
  controller); the tokenizer and change tracking are plain .NET so the Engine can take them later.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths.
- A test that cannot pass until a later task is still written now, with `Skip = "Until Task N"`.
- Follow Ondine's CLAUDE.md rules: one type per file, file-scoped namespaces, warnings as errors,
  every string a user sees through `_()`, no local paths or private repositories in committed files
  (the repository will be public).
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.
- Task 3 is a gate. If TextMateSharp can't run under Native AOT with either version, mark the task
  ⚠️, record what failed in `docs/spikes/coloring.md`, and stop: the rest of this plan changes to
  tree-sitter, and that needs the user.

## Implementation steps

### Task 1: Create the repository skeleton and an empty app window

#### Files
- Create: `OireEditor.slnx`, `global.json`, `.editorconfig`, `.gitattributes`, `.gitignore`,
  `GitVersion.yml`, `LICENSE`, `README.md`, `CLAUDE.md`
- Create: `src/OireEditor/OireEditor.csproj`, `src/OireEditor/Program.cs`,
  `src/OireEditor/Utils/Constants/App.cs`, `src/OireEditor/Ui/SpikeWindow.cs`

#### Steps
- [ ] Copy `.editorconfig`, `.gitattributes`, `global.json` and `GitVersion.yml` from Ondine
  unchanged; copy Ondine's `LICENSE` (Apache 2.0). Add a `.gitignore` for `bin/`, `obj/`,
  `artifacts/`, `TestResults/`, `.vs/`, `*.user`.
- [ ] Create `OireEditor.csproj` from Ondine's, changed to: `OutputType` `WinExe`, `AssemblyName`
  `oire-editor`, `RootNamespace` `Oire.OireEditor`, `PublishAot` true, `SelfContained` true, no
  `PublishSingleFile`; WxKit 0.2.0-preview.1; GitVersion and analyzers as Ondine; warnings as errors
  as Ondine.
- [ ] `App.cs`: `Name = "OireEditor"`, `ManufacturerNameShort = "Oire"`, following Ondine's `App`.
- [ ] `Program.Main` returns an exit code and handles unhandled exceptions as Ondine's does (logging
  comes in Phase 1; write to `Debug` for now). It opens `SpikeWindow`, a frame titled with
  `App.Name`, holding one `TextCtrl` with the styles listed in Context.
- [ ] `OireEditor.slnx` with `/src/`, `/tests/` (empty for now) and `/solution items/` folders, as
  `Ondine.slnx`.
- [ ] `README.md`: one paragraph saying what the project is and that it's in development, plus how to
  build. `CLAUDE.md`: Ondine's rules that apply, adapted to this project, and a pointer to
  `docs/plans/001-v1-roadmap.md`.
- [ ] build and format check pass; the app starts and shows its window

### Task 2: Set up the test project and CI

#### Files
- Create: `tests/OireEditor.Tests/OireEditor.Tests.csproj`, `tests/OireEditor.Tests/Program.cs`,
  `tests/OireEditor.Tests/Gui.cs`, `tests/OireEditor.Tests/xunit.runner.json`
- Create: `tests/OireEditor.Tests/Ui/SpikeWindowTests.cs`
- Create: `.github/workflows/dotnet.yml`
- Modify: `OireEditor.slnx`, `src/OireEditor/OireEditor.csproj` (`InternalsVisibleTo`)

#### Steps
- [ ] Create the test project as Ondine's: xunit.v3 on Microsoft.Testing.Platform, `OutputType`
  `Exe`, `XunitAutoGeneratedEntryPoint` false, AwesomeAssertions, coverlet, a reference to
  `src/OireEditor`, the same target and warning settings. `PublishAot` stays off in tests.
- [ ] Copy Ondine's `Program.cs` and `Gui.cs` (WxKit's GUI-thread harness, cut down) and
  `xunit.runner.json` with parallel test collections off.
- [ ] GUI test: `SpikeWindow` builds on the GUI thread, `AccessibilityInfo.Of(window).Name` is
  "OireEditor", its text control reports the text role, and disposing it raises no unhandled
  exception.
- [ ] `.github/workflows/dotnet.yml` from Ondine's, without the gettext and catalog steps: restore,
  format check, build, test with `--filter-not-trait "Category=Performance"`.
- [ ] validation commands pass

### Task 3: Prove TextMateSharp works under Native AOT (gate)

#### Files
- Create: `scripts/Test-Aot.ps1`, `src/OireEditor/Smoke.cs`
- Modify: `src/OireEditor/OireEditor.csproj`, `src/OireEditor/Program.cs`
- Create: `docs/spikes/coloring.md`

#### Steps
- [ ] Add `TextMateSharp`, `TextMateSharp.Grammars` and `StaticLink.libonigwrap` at the versions in
  Context.
- [ ] `Smoke.Run()`, reached with `--smoke`: loads the C# grammar and the Light+ theme from
  `TextMateSharp.Grammars`, tokenizes a few known lines (including a line that opens a `/*` comment
  and the next line inside it), checks the scopes it expects, and returns exit code 0, or 1 with the
  failure written to `%TEMP%\oire-editor-smoke.txt`.
- [ ] `scripts/Test-Aot.ps1`, modeled on WxKit's `scripts/test-aot.ps1`: publishes `src/OireEditor`
  for `win-x64` with `-c Release -o artifacts/publish`, fails on any warning, runs the executable
  with `--smoke` through `Start-Process -Wait -PassThru`, and fails unless the exit code is 0. It
  also reports the executable's size.
- [ ] If the publish warns or the smoke run fails, try TextMateSharp 3.0.0-preview.1. Suppress a
  trim warning only when it's understood and harmless, each with a comment saying why.
- [ ] Start `docs/spikes/coloring.md` with a "TextMateSharp under Native AOT" section: versions,
  warnings seen and how each was handled, executable size, result. If it failed with both versions,
  this is where the plan stops (see Development approach).
- [ ] tests for `Smoke.Run` in the test project (non-AOT): it returns 0 for the known lines
- [ ] validation commands pass, including `./scripts/Test-Aot.ps1`

### Task 4: Track each edit as one changed range

#### Files
- Create: `src/OireEditor/Editing/TextChange.cs`, `src/OireEditor/Editing/TextChangeTracker.cs`
- Create: `tests/OireEditor.Tests/Editing/TextChangeTrackerTests.cs`

#### Steps
- [ ] `TextChange`: a record of `Start`, `RemovedLength`, `InsertedText`, plus `FirstLine` and
  `LastLine`, the lines in the new text the change touches.
- [ ] `TextChangeTracker`: holds the shadow copy of the text; `Update(string newText)` compares the
  new text with the shadow from the start and from the end, returns the single `TextChange` (or
  null when nothing changed), and replaces the shadow. Comparing from both ends must never overlap:
  for "aa" → "aaa" the change is one inserted "a", not a negative range.
- [ ] tests, success cases: typing a character, deleting, pasting several lines, replacing a
  selection, an edit at the very start and the very end, line numbers for each
- [ ] tests, edge cases: no change, empty to text, text to empty, repeated characters ("aa" →
  "aaa"), a surrogate pair (emoji) inserted and deleted without splitting it, `\n` only (the control
  gives `\n`, never `\r\n`)
- [ ] validation commands pass

### Task 5: Tokenize line by line and stop when the state settles

#### Files
- Create: `src/OireEditor/Coloring/ColorRun.cs`, `src/OireEditor/Coloring/LineTokenizer.cs`,
  `src/OireEditor/Coloring/ThemeColors.cs`, `src/OireEditor/Coloring/GrammarCatalog.cs`
- Create: `tests/OireEditor.Tests/Coloring/LineTokenizerTests.cs`,
  `tests/OireEditor.Tests/Coloring/ThemeColorsTests.cs`

#### Steps
- [ ] `GrammarCatalog`: finds the grammar for a file extension (`.cs`, `.php`, `.cpp`, `.h`, `.hpp`,
  `.js`) from `TextMateSharp.Grammars`, and loads the Light+ and Dark+ themes. Note in
  `docs/spikes/coloring.md` whether a Kotlin grammar is bundled; Phase 1 has to source one if not.
- [ ] `ThemeColors`: turns a token's scopes into a color through the theme, as a Win32 `COLORREF`
  (`0x00BBGGRR`), with the theme's default foreground for unmatched scopes.
- [ ] `ColorRun`: a record of `Start`, `Length`, `Color`, as positions in the document.
  `LineTokenizer` keeps, for each line, the tokenizer state at its end and its color runs, with
  adjacent runs of the same color merged.
- [ ] `LineTokenizer.Apply(TextChange)`: updates its line list for the inserted and removed lines,
  re-tokenizes from the change's first line, and stops at the first line after the change whose end
  state equals the stored one. It returns the range of lines whose colors changed.
  `GetRuns(firstLine, lastLine)` returns the runs for a range of lines.
- [ ] tests, success cases: a C# file's keywords, strings and comments get the theme's colors;
  adjacent same-color tokens merge; editing a word inside a line re-tokenizes only that line
- [ ] tests, state cases: typing `/*` re-tokenizes until the end of the file (or the next `*/`) and
  reports that range; typing the closing `*/` restores the following lines; deleting lines and
  inserting lines keep the stored states aligned with the text
- [ ] validation commands pass

### Task 6: Color the RichEdit control through TOM

#### Files
- Create: `src/OireEditor/Coloring/Tom/NativeMethods.cs`, `src/OireEditor/Coloring/Tom/ITextDocument.cs`,
  `src/OireEditor/Coloring/Tom/ITextRange.cs`, `src/OireEditor/Coloring/Tom/ITextFont.cs`,
  `src/OireEditor/Coloring/Tom/IRichEditOle.cs`, `src/OireEditor/Coloring/Tom/TomColorizer.cs`
- Create: `tests/OireEditor.Tests/Coloring/TomColorizerTests.cs`

#### Steps
- [ ] Declare the TOM interfaces with `[GeneratedComInterface]` and the vtable order of `tom.h` in
  the Windows SDK (see Technical details): only the methods we call are typed, the rest are
  placeholder slots in their exact positions. `ITextDocument`, `ITextRange` and `ITextFont` derive
  from `IDispatch`, which the generator doesn't model, so each starts with four placeholder slots
  for `IDispatch`.
- [ ] `TomColorizer.Attach(TextCtrl)`: sends `EM_GETOLEINTERFACE` to `NativeHandle`, gets
  `IRichEditOle`, and queries it for `ITextDocument`. A failure throws with a message naming the
  step that failed.
- [ ] `TomColorizer.Apply(IEnumerable<ColorRun>)`: freezes the display, suspends undo with
  `Undo(tomSuspend)`, remembers the modified flag (`EM_GETMODIFY`), sets each run's `ForeColor`
  through a TOM range, then restores the modified flag (`EM_SETMODIFY`), resumes undo with
  `Undo(tomResume)`, and unfreezes, all in `finally` so an exception never leaves the control frozen
  or undo suspended. A flag tells the controller to ignore any `TextChanged` raised meanwhile.
- [ ] Try two ways to address runs and keep the faster, recording both timings in
  `docs/spikes/coloring.md`: a new `ITextDocument.Range` per run, or one range moved with
  `SetRange` for every run.
- [ ] GUI tests, success cases: after `Apply`, the `ForeColor` read back through TOM at several
  positions is the run's color; the text is unchanged
- [ ] GUI tests, the clean-control rules: after `Apply`, `IsModified` is still false (and still true
  when it was true), `CanUndo` is false on a fresh control, Undo after a typed character undoes only
  that character, the selection and insertion point are unchanged, and no `TextChanged` reached
  the controller
- [ ] validation commands pass

### Task 7: Keep the visible lines colored while scrolling and typing

#### Files
- Create: `src/OireEditor/Coloring/Viewport.cs`, `src/OireEditor/Coloring/ColoringController.cs`
- Modify: `src/OireEditor/Ui/SpikeWindow.cs`
- Create: `tests/OireEditor.Tests/Coloring/ColoringControllerTests.cs`

#### Steps
- [ ] `Viewport`: the first visible line (`EM_GETFIRSTVISIBLELINE`) and the last (the character at
  the bottom of the client area, through `EM_CHARFROMPOS` with a `POINTL`, then its line), plus a
  margin of 50 lines on each side.
- [ ] `ColoringController` ties the control, a `TextChangeTracker`, a `LineTokenizer` and a
  `TomColorizer` together. On load it tokenizes the whole file, then colors the viewport. On
  `TextChanged` it gets the change, applies it to the tokenizer, and colors the changed lines that
  fall inside the viewport. It remembers which lines are colored, and on `Idle`, `SizeChanged`,
  `MouseWheel` and `KeyDown` it checks the viewport and colors lines that came into view.
- [ ] Measure how long a full tokenization of 5,000 lines takes on load. If it's over 300 ms, color
  the viewport first and tokenize the rest in steps on `Idle`, and record that in
  `docs/spikes/coloring.md`.
- [ ] `SpikeWindow`: File → Open (Ctrl+O) loads a file into the control with coloring; View → Dark
  Theme toggles Light+ and Dark+, re-coloring and setting the control's background from the theme;
  View → Coloring toggles coloring off and on; the status bar shows the last coloring time in
  milliseconds. Every label goes through `_()`.
- [ ] GUI tests: after loading, the first visible lines are colored; after scrolling down, the newly
  visible lines are colored; typing `/*` on a visible line colors the visible lines after it as
  comment; switching the theme changes colors and background
- [ ] validation commands pass

### Task 8: Measure against the budgets

#### Files
- Create: `src/OireEditor/Coloring/SampleSources.cs`, `src/OireEditor/Measuring/ColoringMeasurer.cs`,
  `scripts/Measure-Coloring.ps1`
- Modify: `src/OireEditor/Program.cs`
- Create: `tests/OireEditor.Tests/Coloring/SampleSourcesTests.cs`,
  `tests/OireEditor.Tests/Measuring/ColoringMeasurerTests.cs`

#### Steps
- [ ] `SampleSources.Build(language, lineCount)`: builds a realistic file of exactly `lineCount`
  lines for C#, PHP, C++ and JavaScript by repeating a hand-written block of about 100 lines per
  language. Each block mixes keywords, strings, numbers, single-line comments, multi-line comments
  and doc comments, so the state carries across lines.
- [ ] `ColoringMeasurer`, reached with `--measure-coloring --out <file>`: for each language, opens a
  5,000-line sample in a real `SpikeWindow` and records open-to-viewport-colored time, the full
  tokenization time, and keystroke-to-colored time: 200 typed characters (through `WriteText`, so
  `TextChanged` fires as from the keyboard), at the start, middle and end of the file, timed from
  the write to the end of `Apply`, with the 50th and 95th percentiles. It also records
  `ITextDocument.Range` per run against one moved range. Results are JSON.
- [ ] `scripts/Measure-Coloring.ps1`: runs `./scripts/Test-Aot.ps1`, then the published executable
  with `--measure-coloring --out artifacts/measurements.json`, and prints a readable summary
  against the budgets.
- [ ] tests: `SampleSources` gives exactly the requested line count, each language's sample
  tokenizes without errors, and its sample contains a multi-line comment
- [ ] tests (trait `Category=Performance`, so not in CI): a short measurement run produces JSON with
  every field filled
- [ ] validation commands pass

### Task 9: Record the results and the verdict

#### Files
- Modify: `docs/spikes/coloring.md`

#### Steps
- [ ] Run `./scripts/Measure-Coloring.ps1` on the AOT build and put the numbers in
  `docs/spikes/coloring.md`, each language against each budget, with the machine described (CPU,
  Windows build) so later runs compare fairly.
- [ ] Write the TextMate or tree-sitter verdict from Task 3 and these numbers.
- [ ] Write the measured part of the RichEdit or Scintilla verdict. If a budget is missed, say by how
  much and what was tried.
- [ ] Add the "JAWS and NVDA" section for the manual check, with the steps from Post-completion and
  a blank result for each, for the user to fill in.
- [ ] validation commands pass

### Task 10: Update documentation

#### Steps
- [ ] README: how to build, run, publish with `./scripts/Test-Aot.ps1`, and measure.
- [ ] CLAUDE.md: the coloring rules a later agent needs (TOM only, never the selection; undo
  suspended; the modified flag restored; `TextChanged` ignored while coloring), the TOM vtable
  gotcha, and that `docs/spikes/coloring.md` holds the verdict.
- [ ] Tick Phase 0 in `docs/plans/001-v1-roadmap.md` once the user has filled in the JAWS and NVDA
  results, and change later phases if the verdict changes them.

## Technical details

### Windows messages and TOM constants

- `EM_GETOLEINTERFACE` = `WM_USER + 60` (0x043C); `lParam` receives an `IRichEditOle*`.
- `EM_GETFIRSTVISIBLELINE` = 0x00CE; `EM_CHARFROMPOS` = 0x00D7 (RichEdit takes a `POINTL*` in
  `lParam`); `EM_LINEFROMCHAR` = 0x00C9; `EM_GETMODIFY` = 0x00B8; `EM_SETMODIFY` = 0x00B9.
- `tomSuspend` = -9999995 and `tomResume` = -9999994, passed to `ITextDocument::Undo`.
- IIDs: `IRichEditOle` 00020D00-0000-0000-C000-000000000046; `ITextDocument`
  8CC497C0-A1DF-11CE-8098-00AA0047BE5D; `ITextRange` 8CC497C2-A1DF-11CE-8098-00AA0047BE5D;
  `ITextFont` 8CC497C3-A1DF-11CE-8098-00AA0047BE5D.
- Check every value against `richedit.h`, `richole.h` and `tom.h` in the installed Windows SDK
  before relying on it.

### Declaring the interfaces

The source generator builds vtables in declaration order, so a missing or misplaced method calls the
wrong slot and crashes, or worse, silently does something else. Copy the method order from `tom.h`.
For `ITextDocument` it is `IDispatch`'s four methods, then `GetName`, `GetSelection`,
`GetStoryCount`, `GetStoryRanges`, `GetSaved`, `SetSaved`, `GetDefaultTabStop`,
`SetDefaultTabStop`, `New`, `Open`, `Save`, `Freeze`, `Unfreeze`, `BeginEditCollection`,
`EndEditCollection`, `Undo`, `Redo`, `Range`, `RangeFromPoint`. `ITextRange` and `ITextFont` are
longer; only `SetRange`, `GetFont`, and `SetForeColor` (`put_ForeColor`) are typed, with every
earlier slot a placeholder.

### Flow for one keystroke

1. The user types; RichEdit changes; wx raises `TextChanged`.
2. `ColoringController` reads `Value` and gives it to `TextChangeTracker.Update`, which returns the
   `TextChange`.
3. `LineTokenizer.Apply` re-tokenizes from the changed line until the state settles and returns the
   changed lines.
4. The controller takes the changed lines inside the viewport, gets their runs, and calls
   `TomColorizer.Apply`.
5. Reading `Value` copies the whole text on every keystroke; Task 8 measures whether that matters at
   5,000 lines.

### Spike results file

`docs/spikes/coloring.md` sections: TextMateSharp under Native AOT; tokenizer timings; TOM timings
(per-run range against one moved range); budgets met or missed per language; verdict TextMate or
tree-sitter; verdict RichEdit or Scintilla; JAWS and NVDA results (filled in by the user).

## Post-completion

- **JAWS and NVDA check, by the user**, on the AOT build with a 5,000-line C# sample open:
  - arrow up and down through colored lines: each line reads normally, with no extra speech;
  - type inside a line and open and close a `/*` comment: no stray announcements while coloring
    runs, and the caret and the selection stay where they were;
  - Page Down several times quickly: nothing stutters or repeats;
  - JAWS Say All (Insert+Down Arrow) through a screen of colored code;
  - JAWS Insert+F on a keyword and on a comment: the color reported matches the theme;
  - Ctrl+Z after typing: only the typing is undone, never a color.
- Record the results in `docs/spikes/coloring.md`, then decide RichEdit or Scintilla. If it's
  Scintilla, the Phase 1 plan starts with making `StyledTextCtrl` read well with screen readers.
- The repository is local only. Creating it on GitHub (private, under Oire, until the real name) is
  the user's call; CI only runs once it exists.
