# Phase 0: coloring spike

> **Phase numbers.** On 2026-12-20 a new Phase 2 (first release, `003-first-release.md`) came in, and
> the phases after Phase 1 moved one number later. This plan keeps the numbers it was written with:
> its Phase 2 is now Phase 3 (search), 3 is 4 (language servers), 4 is 5 (agent and WSL), 5 is 6 (SSH)
> and 6 is 7 (the v1 release); the plan files moved the same way (`003` is now `004`, and so on).

## Overview

Syntax coloring is mandatory in v1, and it's the part most likely to break the design. This phase
builds the coloring pipeline for real, tested and in the shape the editor will use it, inside a
minimal window, and measures it. Nothing else of the editor is built yet.

The pipeline: a `TextCtrl` with `MultiLine | Rich2` (the Windows RichEdit control) shows the text;
TextMateSharp tokenizes it line by line with VS Code's grammars and themes; the colors are applied
through RichEdit's Text Object Model (TOM) so they stay out of the undo history, don't mark the text
modified, don't move the selection, and raise no change events. WxKit 0.2.0-preview.3 added
`TextCtrl.SetStyle`, but on Windows wxWidgets implements it by selecting the range and sending
`EM_SETCHARFORMAT` (`src/msw/textctrl.cpp`, `MSWSetCharFormat` and `SetStyle`), which moves the
selection and goes into RichEdit's undo history, so TOM stays the only clean way to color the
control.

The phase ends with a verdict, written in `docs/spikes/coloring.md`:

- **Native AOT or not**: does the app, with TextMateSharp and the TOM interop, publish and run as
  a Native AOT executable? AOT is preferred, not required: if it doesn't work within the limits in
  Development approach, the app publishes as a single-file .NET executable, as Ondine does.
- **TextMate or tree-sitter**: does TextMateSharp work at all, with or without AOT? Only if it
  doesn't does coloring move to tree-sitter.
- **RichEdit or Scintilla**: is TOM coloring fast and clean enough in the published build, does it
  stay silent to screen readers, and does JAWS read the control normally while coloring runs? If not,
  the fallback is WxKit's `StyledTextCtrl` (Scintilla), which WxKit already binds, with screen reader
  work of its own.

See `docs/plans/000-master-plan.md` for the whole design. This phase also creates the repository's
skeleton (solution, conventions, tests, CI) that every later phase builds on.

## Done when

- [x] the published build (Native AOT, or single-file if AOT was dropped in Task 3) is one
  executable with nothing beside it, published with no trim, AOT or linker warnings, and its
  `--smoke` run, started from a folder holding only the executable, exits 0
  after coloring a sample in a real window and reading a keyword's color back through TOM
- [x] opening a 5,000-line C#, PHP, C++ or JavaScript file shows the visible lines colored with the
  Light+ or Dark+ theme, and scrolling colors the newly visible lines
- [x] typing re-colors only what changed: opening a `/*` comment colors the following lines as
  comment, including ones scrolled to afterwards, and closing it restores them
- [x] tests prove coloring leaves the text, the modified flag, the undo history and the selection
  unchanged, raises no `TextChanged`, and raises none of the events a screen reader announces
  (⚠️ until Task 12, coloring raised UI Automation text and value changes, see Task 7; ➕ with
  RichEdit's own UI Automation provider refused, the silence tests pass. The focused caret is
  still recreated once per coloring, which the manual check covers)
- [x] `--measure-coloring` writes timings for each sample language from the published build, and
  `docs/spikes/coloring.md` records them against the budgets: visible lines colored within 300 ms
  of opening; keystroke to colored text under 16 ms at the 95th percentile, at the start, middle and
  end of a 5,000-line file, and for typing `/*` near the top; Page Down to colored text
- [x] `docs/spikes/coloring.md` gives the verdict for TextMate or tree-sitter, and the measured part
  of the RichEdit or Scintilla verdict, with the JAWS and NVDA section ready for the manual check
- [x] all validation commands pass

## Validation commands

- build: `dotnet build Punctum.slnx`
- test: `dotnet test --project tests/Punctum.Tests`
- format check: `dotnet format Punctum.slnx --verify-no-changes`
- publish and smoke run (from Task 3): `./scripts/Test-Publish.ps1`
- measurements (from Task 10, not in CI): `./scripts/Measure-Coloring.ps1`

## Context

### Reference repositories

- **Ondine** (`github.com/Oire/ondine`): the conventions to copy.
  Its `CLAUDE.md` holds the rules; `.editorconfig`, `.gitattributes`, `global.json`,
  `GitVersion.yml`, `Ondine.slnx`, `src/Ondine/Ondine.csproj`, `tests/Ondine.Tests/` (custom
  `Program.cs`, `Gui.cs`, `xunit.runner.json`) and `.github/workflows/dotnet.yml` are the files to
  copy and adapt. `src/Ondine/Utils/Constants/App.cs` shows the `App` constants class.
- **WxKit** (`github.com/trypsynth/wxkit`):
  `samples/csharp/Editor/EditorFrame.cs` shows a `TextCtrl` editor with menus;
  `samples/csharp/Editor/Program.cs` shows `--smoke` running inside `Application.Run`;
  `tests/WxKit.Tests/Gui.cs` and `Program.cs` are the GUI-thread test harness;
  `scripts/test-aot.ps1` publishes and runs samples with `--smoke` and a timeout;
  `docs/design/building-and-packaging.md` explains Native AOT and static linking.

### WxKit facts the tasks rely on

- `Window.NativeHandle` (`src/WxKit/Window.cs`) is the HWND on Windows, valid until the window is
  destroyed.
- `new TextCtrl(parent, value, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 |
  TextCtrlStyle.ProcessTab | TextCtrlStyle.DontWrap)`. (➕ 0.2.0-preview.2 removed
  `TextCtrlStyle.HorizontalScrollBar`, which was only another name for `DontWrap`.)
- ➕ WxKit changed since this plan was written: use 0.2.0-preview.3. Preview 2 renamed event
  argument classes to `…EventArgs` (`KeyEventArgs`, `MouseEventArgs`, `ScrollWinEventArgs`,
  `NativeEventArgs`) and `EventType` members to the events they back (`EventType.MenuItemClick`,
  `EventType.SizeChanged`, `EventType.TextChanged`); `Window`'s own events keep their names.
  Preview 3 added `Window.Accelerators`, `TextCtrl.SetStyle`/`GetStyle` (not used for coloring, see
  Overview) and more. Read the release notes (`gh release view v0.2.0-preview.3 -R
  trypsynth/wxkit`, and preview.2) and the local WxKit source when an API name in this plan doesn't
  compile. The `ScrollWin*` events now exist on `ScrolledWindow` but still not on `Window`.
- A Rich2 control on Windows counts a line break as one character, as `Value` does, so positions
  in the control and in `Value` agree (comment in `EditorFrame.cs`).
- WxKit 0.2 positions are `int`: `InsertionPoint`, `LastPosition`, `LineCount`, `GetLineLength`,
  `GetLineText`, `PositionFromColumnAndLine`, `TryGetColumnAndLine`, `HitTest(Point, out int)`,
  `ShowPosition`, `SetSelection`, `SelectionStart`, `SelectionLength`, `IsModified`, `CanUndo`,
  `EmptyUndoBuffer`, `WriteText`, `Replace`, `ChangeValue`.
- Events are C# events: `TextChanged`, `KeyDown`, `CharTyped`, `SizeChanged`, `MouseWheel`, `Idle`
  on `Window`. `TextCtrl` has no scroll events and no first-visible-line API; use the HWND.
  WxKit already generates the `wxEVT_SCROLLWIN_*` event types and `ScrollWinEvent` but doesn't
  name them as events on `Window`; Task 13 adds them upstream. wxWidgets itself has no
  first-visible-line API for `wxTextCtrl`, so that stays on the HWND.
- `Window.Freeze()`, `Thaw()`, `IsFrozen`; `BackgroundColor` for the control's background.
- Every WxKit call happens on the GUI thread; other threads go through `Application.Post`.
- Native AOT: `<PublishAot>true</PublishAot>` and a runtime identifier. WxKit links statically under
  AOT and ships nothing beside the executable. Publishing needs Visual Studio or the Build Tools
  with C++; if `vswhere.exe` isn't found, add `%ProgramFiles(x86)%\Microsoft Visual
  Studio\Installer` to PATH.
- `AccessibilityInfo.Of(window)` returns role, name and state as MSAA reports them.
- `Gui.WaitUntil` waits up to `Gui.Timeout` (10 seconds); GUI tests must fit inside it in a Debug
  build.

### Packages (pinned exact, never floating)

- `WxKit` 0.2.0-preview.3, the latest on nuget.org (0.2 is where WxKit is heading; its positions are
  `int`). Move to a later 0.2 preview when one is published, if it helps.
- `TextMateSharp` 2.0.5 and `TextMateSharp.Grammars` 2.0.5. If 2.0.5 fails under AOT, try
  3.0.0-preview.1 once before dropping AOT.
- `StaticLink.libonigwrap` 1.0.11.3: static Oniguruma libraries for Native AOT, so the regex engine
  TextMate grammars need is linked into the executable. Check that its Onigwrap version matches
  what TextMateSharp depends on. Remove it if AOT is dropped.
- `GitVersion.MsBuild`, `Microsoft.CodeAnalysis.NetAnalyzers`, `xunit.v3`, `AwesomeAssertions`,
  `coverlet.collector`: the same versions as Ondine.

### Decisions already made (do not revisit)

- Names: solution `Punctum.slnx`, project `src/Punctum`, namespace `Oire.Punctum`,
  assembly `punctum`, test project `tests/Punctum.Tests`.
- Only the App and Tests projects exist in this phase. Engine and Agent come with the phases that
  need them.
- The app targets `net10.0-windows10.0.19041.0`, `win-x64`, with `PublishAot` true from the start
  (unless Task 3 drops it) and `SelfContained` false, as Ondine: a Native AOT publish is
  self-contained anyway, and a
  self-contained app can't be referenced by the framework-dependent test executable (NETSDK1151).
  ➕ Task 3 found that the SDK refuses an AOT publish of a project that says `SelfContained` false
  (NETSDK1102), so the project also sets `PublishSelfContained` true, which applies only to
  `dotnet publish`.
- Colors go on through TOM ranges, never through selection plus `EM_SETCHARFORMAT`: moving the
  selection makes screen readers announce it. That includes the default text color for a theme.
- The tokenizer and change tracking are plain .NET with no WxKit reference, so the Engine can take
  them later; only `Coloring/Tom`, `Viewport` and the controller touch the control. (➕
  `UiaProviderBlocker`, Task 12, also subclasses the control's window.)

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths.
- A test that cannot pass until a later task is still written now, with `Skip = "Until Task N"`.
- Follow Ondine's CLAUDE.md rules: one type per file, file-scoped namespaces, warnings as errors,
  every string a user sees through `_()`, no local paths or private repositories in committed files
  (the repository will be public).
- GUI tests run on CI's `windows-latest` with no screen reader: show frames at a fixed size, use a
  few hundred lines rather than 5,000, scroll with `ShowPosition` or `EM_LINESCROLL`, and wait with
  `Gui.WaitUntil` (scrolling this way raises no `SizeChanged`, `MouseWheel` or `KeyDown`).
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.
- Native AOT is preferred, not required; don't fight it. Task 3 tries it with TextMateSharp 2.0.5,
  then once with 3.0.0-preview.1, fixing only warnings that are understood and solved by a
  suppression with a reason or a setting. No patching or forking TextMateSharp or Onigwrap, no
  custom native builds, no hand-written trimming descriptors for someone else's library. If that
  isn't enough, drop AOT as Task 3 describes, record why in `docs/spikes/coloring.md`, and carry
  on: every later task works the same either way. The same rule applies if the TOM interop fails
  under AOT in Task 9.
- Task 3 is a gate only for TextMateSharp itself. If it can't tokenize even without AOT, mark the
  task ⚠️, record what failed in `docs/spikes/coloring.md`, and stop: coloring changes to
  tree-sitter, and that needs the user.

## Implementation steps

### Task 1: Create the repository skeleton and an empty app window

#### Files
- Create: `Punctum.slnx`, `global.json`, `.editorconfig`, `.gitattributes`, `.gitignore`,
  `GitVersion.yml`, `LICENSE`, `README.md`, `CLAUDE.md`
- Create: `src/Punctum/Punctum.csproj`, `src/Punctum/Program.cs`,
  `src/Punctum/Utils/Constants/App.cs`, `src/Punctum/Utils/Constants/ExitCode.cs`,
  `src/Punctum/Ui/SpikeWindow.cs`

#### Steps
- [x] Copy `.editorconfig`, `.gitattributes`, `global.json` and `GitVersion.yml` from Ondine
  unchanged; copy Ondine's `LICENSE` (Apache 2.0). Add a `.gitignore` for `bin/`, `obj/`,
  `artifacts/`, `TestResults/`, `.vs/`, `*.user`.
- [x] Create `Punctum.csproj` from Ondine's, changed to: `OutputType` `WinExe`, `AssemblyName`
  `punctum`, `RootNamespace` `Oire.Punctum`, `PublishAot` true, `SelfContained` false with a
  comment saying why (see Decisions), no `PublishSingleFile`, `AllowUnsafeBlocks` true (the COM
  source generator and `LibraryImport` need it); WxKit 0.2.0-preview.3; GitVersion and analyzers as
  Ondine; warnings as errors as Ondine.
- [x] `App.cs`: `Name = "Punctum"`, `ManufacturerNameShort = "Oire"`, following Ondine's `App`;
  `ExitCode.cs` copied from Ondine. Every constant the app needs lives in `Utils/Constants`, as in
  Ondine and Sic (see Technical details).
- [x] `Program.Main` returns an `ExitCode` and handles unhandled exceptions as Ondine's does (logging
  comes in Phase 1; write to `Debug` for now). It opens `SpikeWindow`, a frame titled with
  `App.Name`, holding one `TextCtrl` with the styles listed in Context.
- [x] `Punctum.slnx` with `/src/`, `/tests/` (empty for now) and `/solution items/` folders, as
  `Ondine.slnx`.
- [x] `README.md`: one paragraph saying what the project is and that it's in development, plus how to
  build. `CLAUDE.md`: Ondine's rules that apply, adapted to this project, and a pointer to
  `docs/plans/000-master-plan.md`.
- [x] build and format check pass; the app starts and shows its window

### Task 2: Set up the test project and CI

#### Files
- Create: `tests/Punctum.Tests/Punctum.Tests.csproj`, `tests/Punctum.Tests/Program.cs`,
  `tests/Punctum.Tests/Gui.cs`, `tests/Punctum.Tests/xunit.runner.json`
- Create: `tests/Punctum.Tests/Ui/SpikeWindowTests.cs`
- Create: `.github/workflows/dotnet.yml`
- Modify: `Punctum.slnx`, `src/Punctum/Punctum.csproj` (`InternalsVisibleTo`)

#### Steps
- [x] Create the test project as Ondine's: xunit.v3 on Microsoft.Testing.Platform, `OutputType`
  `Exe`, `SelfContained` false, `XunitAutoGeneratedEntryPoint` false, AwesomeAssertions, coverlet, a
  reference to `src/Punctum`, the same target and warning settings. `PublishAot` stays off in
  tests.
- [x] Copy Ondine's `Program.cs` and `Gui.cs` (WxKit's GUI-thread harness, cut down) and
  `xunit.runner.json` with parallel test collections off.
- [x] GUI test: `SpikeWindow` builds on the GUI thread, `AccessibilityInfo.Of(window).Name` is
  "Punctum", its text control reports the text role, and disposing it raises no unhandled
  exception.
- [x] `.github/workflows/dotnet.yml` from Ondine's, without the gettext and catalog steps: restore,
  format check, build, test.
- [x] validation commands pass

### Task 3: Prove TextMateSharp works, and settle Native AOT (gate)

#### Files
- Create: `scripts/Test-Publish.ps1`, `src/Punctum/Smoke.cs`, `docs/spikes/coloring.md`
- Modify: `src/Punctum/Punctum.csproj`, `src/Punctum/Program.cs`
- Create: `tests/Punctum.Tests/SmokeTests.cs`

#### Steps
- [x] Add `TextMateSharp`, `TextMateSharp.Grammars` and `StaticLink.libonigwrap` at the versions in
  Context. Set `<TrimmerSingleWarn>false</TrimmerSingleWarn>` so each trim warning shows on its own
  instead of one summary warning per package.
- [x] `Smoke.Run(expectations, failureFile)`, reached with `--smoke`: loads the C# grammar and the
  Light+ theme from `TextMateSharp.Grammars`, tokenizes a few known lines (including a line that
  opens a `/*` comment and the next line inside it), checks the scopes in `expectations`, and returns
  `ExitCode.Success`, or `ExitCode.Error` with the failure written to `failureFile`. `--smoke` passes the built-in
  expectations and `%TEMP%\punctum-smoke.txt`. (➕ An expectation is a `SmokeExpectation` record,
  in a file of its own; `--smoke` and the failure file's name are in `Utils/Constants/CommandLine`.)
- [x] `scripts/Test-Publish.ps1`, modeled on WxKit's `scripts/test-aot.ps1`:
  - publishes `src/Punctum` for `win-x64` with `-c Release -o artifacts/publish`;
  - fails on any `warning IL\d+` or `warning LNK\d+` in the output (a C runtime mismatch between
    `StaticLink.libonigwrap` and WxKit's static libraries shows up as LNK4098 or LNK2038);
  - fails if `artifacts/publish` holds anything besides `punctum.exe` and its `.pdb` (a stray
    `libonigwrap.dll` would hide a failed static link);
  - copies the executable alone into a new temporary folder and runs `--smoke` there with
    `Start-Process -PassThru`, `WaitForExit` with a 60-second timeout and `Stop-Process` on timeout,
    as WxKit's script does; fails unless the exit code is 0, printing the failure file if there is
    one;
  - reports the executable's size.
- [x] If the publish warns or the smoke run fails, try TextMateSharp 3.0.0-preview.1 once. Suppress
  a trim warning only when it's understood and harmless, each with a comment saying why. (Not
  needed: 2.0.5 published with no warning and passed the smoke run.)
- [x] If AOT still fails (within the limits in Development approach), drop it: set `PublishAot`
  false and publish as Ondine does, single-file and framework-dependent, with
  `PublishReadyToRun` true for startup and `IncludeNativeLibrariesForSelfExtract` true so the
  native libraries stay inside the one executable; remove `StaticLink.libonigwrap` and
  `TrimmerSingleWarn`. `Test-Publish.ps1` publishes whichever mode the project file sets, and its
  checks stay the same. The smoke run must then pass in that mode; if TextMateSharp fails even
  there, this is where the plan stops. (Not needed: Native AOT is kept.)
- [x] Start `docs/spikes/coloring.md` with a "TextMateSharp and Native AOT" section: versions,
  warnings seen and how each was handled, AOT kept or dropped and why, executable size, startup
  time to the window, result.
- [x] tests (non-AOT): `Smoke.Run` returns 0 with the built-in expectations; with a wrong expectation
  it returns 1 and writes a failure file that names the line and scope, in a test folder rather
  than the real `%TEMP%`
- [x] validation commands pass, including `./scripts/Test-Publish.ps1`

### Task 4: Track each edit as one changed range

#### Files
- Create: `src/Punctum/Editing/TextChange.cs`, `src/Punctum/Editing/TextChangeTracker.cs`
- Create: `tests/Punctum.Tests/Editing/TextChangeTrackerTests.cs`

#### Steps
- [x] `TextChange`: a record of `Start`, `RemovedLength`, `InsertedText`, `FirstLine` (the line the
  change starts on), `RemovedLineCount` (line breaks in the removed text) and `InsertedLineCount`
  (line breaks in the inserted text).
- [x] `TextChangeTracker`: holds the shadow copy of the text; `Update(string newText)` compares the
  new text with the shadow from the start and from the end, returns the single `TextChange` (or
  null when nothing changed), and replaces the shadow. Comparing from both ends must never overlap:
  for "aa" → "aaa" the change is one inserted "a", not a negative range.
- [x] tests, success cases: typing a character, deleting, pasting several lines, deleting several
  lines, replacing a selection that spans lines, an edit at the very start and the very end; for
  each, `FirstLine`, `RemovedLineCount` and `InsertedLineCount`
- [x] tests, edge cases: no change, empty to text, text to empty, repeated characters ("aa" →
  "aaa"), a surrogate pair (emoji) inserted and deleted without splitting it, `\n` only (the control
  gives `\n`, never `\r\n`)
- [x] validation commands pass

### Task 5: Tokenize line by line and stop when the state settles

#### Files
- Create: `src/Punctum/Coloring/ColorRun.cs`, `src/Punctum/Coloring/LineTokenizer.cs`,
  `src/Punctum/Coloring/ThemeColors.cs`, `src/Punctum/Coloring/GrammarCatalog.cs`,
  `src/Punctum/Coloring/SampleSources.cs`
- ➕ Also created, one type per file: `src/Punctum/Coloring/LineRange.cs` (what `Apply` returns),
  `src/Punctum/Coloring/TokenizedLine.cs` (a line's entry), `src/Punctum/Coloring/SampleLanguage.cs`
- Create: `tests/Punctum.Tests/Coloring/LineTokenizerTests.cs`,
  `tests/Punctum.Tests/Coloring/ThemeColorsTests.cs`,
  `tests/Punctum.Tests/Coloring/GrammarCatalogTests.cs`,
  `tests/Punctum.Tests/Coloring/SampleSourcesTests.cs`

#### Steps
- [x] `GrammarCatalog`: finds the grammar for a file extension (`.cs`, `.php`, `.cpp`, `.h`, `.hpp`,
  `.js`) from `TextMateSharp.Grammars`, and loads the Light+ and Dark+ themes. Note in
  `docs/spikes/coloring.md` whether a Kotlin grammar is bundled; Phase 1 has to source one if not.
- [x] `ThemeColors`: turns a token's scopes into a color through the theme, as a Win32 `COLORREF`
  (`0x00BBGGRR`), with the theme's default foreground for unmatched scopes; it also exposes the
  theme's default foreground and background.
- [x] Note in `docs/spikes/coloring.md`, for each language, whether its grammar gives a function or
  method declaration's name a scope that a call doesn't get (for example
  `entity.name.function.definition.cpp` against `entity.name.function.call.cpp`). Phase 3's
  method navigation (F7, Shift+F7) uses the language server's document symbols, and falls back to
  these scopes with no server only for the languages where they tell declarations from calls.
- [x] `SampleSources.Build(language, lineCount)`: a realistic file of exactly `lineCount` lines for
  C#, PHP, C++ and JavaScript, built by repeating a hand-written block of about 100 lines per
  language. Each block mixes keywords, strings, numbers, single-line comments, multi-line comments
  and doc comments, so the state carries across lines. Tests and the measurements both use it.
- [x] `ColorRun`: a record of `Start`, `Length`, `Color`. `LineTokenizer` keeps, for each line, its
  start position in the document, the tokenizer state at its end, and its runs relative to the line
  start, with adjacent runs of the same color merged.
  - `Load(string text)` tokenizes the whole text.
  - `Apply(TextChange change, string newText)` removes `RemovedLineCount` and inserts
    `InsertedLineCount` line entries at `change.FirstLine`, shifts the start positions of the lines
    after the change, re-tokenizes from `FirstLine` using `newText`, and stops at the first line
    after the change whose end state equals the stored one. It returns the range of lines whose
    colors changed.
  - `GetRuns(firstLine, lastLine)` returns the runs for a range of lines as document positions.
- [x] tests, success cases: a C# file's keywords, strings and comments get the theme's colors;
  adjacent same-color tokens merge; editing a word inside a line re-tokenizes only that line; after
  inserting text on line 2, `GetRuns` for line 40 returns positions shifted by the inserted length
- [x] tests, state and alignment cases: typing `/*` re-tokenizes until the end of the file (or the
  next `*/`) and reports that range; typing the closing `*/` restores the following lines; deleting
  and inserting several lines leave the stored line count and start positions matching `newText`
- [x] tests for `GrammarCatalog` (each listed extension resolves, an unknown extension returns none)
  and `SampleSources` (exact line count, each language tokenizes without errors, each contains a
  multi-line comment)
- [x] validation commands pass

### Task 6: Color the RichEdit control through TOM

#### Files
- Create: `src/Punctum/Utils/Constants/RichEdit.cs`, `src/Punctum/Utils/Constants/Tom.cs`
- Create: `src/Punctum/Coloring/Tom/NativeMethods.cs`, `src/Punctum/Coloring/Tom/ITextDocument.cs`,
  `src/Punctum/Coloring/Tom/ITextRange.cs`, `src/Punctum/Coloring/Tom/ITextFont.cs`,
  `src/Punctum/Coloring/Tom/RangeMode.cs`, `src/Punctum/Coloring/Tom/TomColorizer.cs`
- Create: `tests/Punctum.Tests/Coloring/TomColorizerTests.cs`
- ➕ `TomColorizer` also has `GetColor(position)`, reading a color back through TOM (the tests,
  and Task 9's smoke run), `IsColoring` (see the `TextChanged` step), and an internal `IsFrozen`,
  TOM's freeze count, for the error-path test, which checks it as well as wx's `Window.IsFrozen`
  (wx doesn't see `ITextDocument::Freeze`).

#### Steps
- [x] Declare the TOM interfaces with `[GeneratedComInterface]` in the vtable order of `tom.h` (see
  Technical details): only the methods we call are typed, every other slot is a placeholder in its
  exact position. `ITextDocument`, `ITextRange` and `ITextFont` derive from `IDispatch`, which the
  generator doesn't model, so each starts with four placeholder slots. `tom.h`'s `long` is `int` in
  C#. Typed: `ITextDocument` `Freeze`, `Unfreeze`, `Undo`, `Range`; `ITextRange` `GetFont`,
  `SetRange`; `ITextFont` `GetForeColor`, `SetForeColor`.
- [x] `TomColorizer.Attach(TextCtrl)`: sends `EM_GETOLEINTERFACE` to `NativeHandle`, calls
  `Marshal.QueryInterface` on the returned pointer with `ITextDocument`'s IID, wraps the result with
  `StrategyBasedComWrappers.GetOrCreateObjectForComInstance`, and releases both raw pointers (no
  `IRichEditOle` declaration is needed). A failure throws with a message naming the step that
  failed. `Dispose` releases the document and must be called before the control is destroyed.
- [x] `TomColorizer.Apply(IEnumerable<ColorRun>, RangeMode)`: calls `ITextDocument.Freeze`,
  suspends undo with `Undo(tomSuspend)`, remembers the modified flag (`EM_GETMODIFY`), sets each
  run's color through `ITextFont.SetForeColor`, then restores the modified flag (`EM_SETMODIFY`),
  resumes undo with `Undo(tomResume)`, and calls `Unfreeze`, all in `finally` so an exception never
  leaves the control frozen or undo suspended. `RangeMode` picks how runs are addressed: a new
  `ITextDocument.Range` per run, or one range moved with `SetRange`. Both stay until Task 11
  measures them in the published build. Every range and font object is released at once with
  `ComObject.FinalRelease`, so thousands of them don't wait for the finalizer and skew the timings.
- [x] `TomColorizer.SetDefaultColor(COLORREF)`: sets the whole story's color the same way, for a
  theme's default foreground, so text not yet colored isn't black on a dark background.
- [x] GUI tests, success cases (both `RangeMode`s): after `Apply`, `GetForeColor` read back at
  several positions is the run's color; the text is unchanged; `SetDefaultColor` colors text no run
  covered
- [x] GUI tests, the clean-control rules, each with its baseline first:
  - call `EmptyUndoBuffer` and check `CanUndo` is false; after `Apply` it's still false;
  - `IsModified` is still false after `Apply`, and still true when it was true;
  - without coloring, a character written with `WriteText` at the insertion point can be undone on
    its own; with `Apply` between the write and Undo, Undo still removes only that character;
  - the selection and insertion point are unchanged;
  - a counter on the control's `TextChanged` stays at zero during `Apply`. If RichEdit does raise
    it, record that in `docs/spikes/coloring.md` and keep an ignore flag for the controller (tested
    in Task 8). (➕ RichEdit does: `EN_CHANGE` for every color set, so `TextChanged` once per run.
    Recorded; the flag is `TomColorizer.IsColoring`, and the test checks every such event comes
    while it's true.)
- [x] GUI tests, error paths: `Attach` to a plain `MultiLine` control without `Rich2` throws, naming
  the failing step; `Apply` with a run sequence that throws partway leaves `IsFrozen` false, undo
  resumed (a written character then undoes on its own) and the modified flag restored
- [x] validation commands pass

### Task 7: Prove coloring raises nothing a screen reader announces

#### Files
- Create: `src/Punctum/Utils/Constants/WinEvent.cs`
- Create: `tests/Punctum.Tests/Accessibility/WinEventRecorder.cs`,
  `tests/Punctum.Tests/Accessibility/UiaEventRecorder.cs`,
  `tests/Punctum.Tests/Accessibility/ColoringSilenceTests.cs`
- Modify: `tests/Punctum.Tests/Punctum.Tests.csproj` (UI Automation client)
- ➕ Also created, one type per file: `tests/Punctum.Tests/Accessibility/RecordedWinEvent.cs`,
  `RecordedUiaEvent.cs`, `WinEventProc.cs` (the hook's callback) and `NativeMethods.cs`
  (`SetWinEventHook`, `UnhookWinEvent`)

Screen readers hear an edit control through two channels: MSAA WinEvents, and UI Automation events,
which RichEdit raises from its own UI Automation provider. A WinEvent hook doesn't see the second, so
coloring has to be proved silent on both.

#### Steps
- [x] `WinEventRecorder`: a test helper that calls `SetWinEventHook` with `WINEVENT_OUTOFCONTEXT` on
  the GUI thread (its callbacks arrive through that thread's message loop), records events for one
  window handle, and unhooks on `Dispose`. It records the events a screen reader acts on for an edit
  control (see Technical details): value changes, selection and text-selection changes, caret
  location changes, and content scrolled.
- [x] `UiaEventRecorder`: a test helper on the managed UI Automation client
  (`System.Windows.Automation`, which the test project gets with `<UseWPF>true</UseWPF>`; only the
  test project, so the app's AOT build is untouched). It finds the control with
  `AutomationElement.FromHandle`, subscribes to `TextPattern.TextChangedEvent`,
  `TextPattern.TextSelectionChangedEvent` and property changes of `ValuePattern.ValueProperty` on
  that element, records them with their arrival time, and unsubscribes on `Dispose`. It subscribes
  and unsubscribes from the test thread, never the GUI thread: a UI Automation client calling into
  its own process's GUI thread from that thread deadlocks. Its handlers run on UI Automation's own
  threads, so the record is thread-safe.
- [x] Control tests first, so a silent recorder can't pass by accident: writing a character with
  `WriteText` is recorded by `WinEventRecorder` as a value change, and by `UiaEventRecorder` as a
  text change. The UI Automation test also measures how long the event took to arrive and
  asserts it's under the quiet period below. (➕ RichEdit raises no `EVENT_OBJECT_VALUECHANGE` of
  its own: typing gives the caret's location change and a text-selection change, and value
  changes come only from UI Automation passing its provider's events on, while a client listens.
  So there are two WinEvent control tests: a text-selection change on its own, and a value change
  with a UI Automation client listening.)
- [x] GUI test: on a shown control with a few hundred lines of C#, start both recorders, call `Apply`
  for the visible lines, pump messages until idle with `Gui.WaitUntil`, then wait a quiet period of
  500 ms (UI Automation delivers events asynchronously, so there's nothing to wait for when none
  come), and expect no events on either recorder. (⚠️ Written, and fails: coloring is not silent.
  Every run whose color changes raises one or two UI Automation text changes and as many value
  changes, which UI Automation also passes on as two `EVENT_OBJECT_VALUECHANGE` WinEvents per
  run; and the focused control's caret is recreated once per `Apply`. Clearing `ENM_CHANGE`,
  `SetNotificationMode(tomFalse)`, `WM_SETREDRAW` and temporary formatting don't silence them. The
  test stays strict and is skipped with a "⚠️" reason naming the events and counts, so the manual
  JAWS and NVDA check decides RichEdit or Scintilla. See `docs/spikes/coloring.md`.)
- [x] GUI test: the same for `SetDefaultColor`. (⚠️ Written, fails the same way, and is skipped the
  same way. It colors with Dark+'s default, since Light+'s is the black the text already has,
  which would prove nothing.)
- [x] ➕ Temporary formatting (`ITextFont::Reset(tomApplyTmp)`, `SetForeColor`,
  `Reset(tomApplyNow)`), tried once as the user asked: it shows the colors, keeps them through
  typing and scrolling, and keeps the control clean, but raises the same events as ordinary
  formatting, so `TomColorizer` keeps ordinary formatting. Recorded in `docs/spikes/coloring.md`.
- [x] ➕ `TomColorizer` clears `ENM_CHANGE` from the event mask while coloring and puts it back
  (also when the runs throw), so coloring raises no `TextChanged` at all (it raised one per run).
  Task 8's controller doesn't need to ignore `TextChanged` for colors; `IsColoring` stays (➕
  removed in the review of the spike: it guarded nothing).
  `TomColorizerTests` checks it (`RaisesNoTextChangedWhileColoring`, and the throwing-runs test).
- [x] If `<UseWPF>` brings build or analyzer trouble into the test project, use the COM
  `IUIAutomation` client from `UIAutomationCore` through the COM source generator instead, and note
  it in `docs/spikes/coloring.md`. (Not needed: `UseWPF` only dropped `System.IO` from the implicit
  usings, which the project puts back; noted.)
- [x] Record in `docs/spikes/coloring.md` which events, if any, coloring raised, on each channel.
- [x] validation commands pass (the three silence tests skipped, ⚠️ above)

### Task 8: Keep the visible lines colored while scrolling and typing

#### Files
- Create: `src/Punctum/Coloring/Viewport.cs`, `src/Punctum/Coloring/ColoringController.cs`
- Modify: `src/Punctum/Ui/SpikeWindow.cs` (create the controller for its text control)
- Create: `tests/Punctum.Tests/Coloring/ColoringControllerTests.cs`
- ➕ Also created: `src/Punctum/Coloring/ShownColorTracker.cs` (the colors each line shows, so no
  color is set twice; see the controller step) and its tests,
  `tests/Punctum.Tests/Coloring/ViewportTests.cs`, and `src/Punctum/Coloring/Tom/PointL.cs` (the
  `POINTL` `EM_CHARFROMPOS` takes, with a `SendMessage` overload for it in `NativeMethods`)
- ➕ Also modified: `src/Punctum/Coloring/LineTokenizer.cs` and its tests (tokenizing in steps,
  see the `Load` step)

#### Steps
- [x] `Viewport`: the first visible line (`EM_GETFIRSTVISIBLELINE`) and the last (the character at
  the bottom of the client area through `EM_CHARFROMPOS` with a `POINTL`, then its line through
  `EM_EXLINEFROMCHAR`, which handles positions past 64K), plus a margin of 50 lines on each side.
- [x] `ColoringController` ties the control, a `TextChangeTracker`, a `LineTokenizer` and a
  `TomColorizer` together (➕ `SpikeWindow` creates it for C# in Light+ and disposes it on
  `Closing`; when the window is destroyed without closing, the controller releases its TOM
  document on the control's `Disposed`):
  - on load it calls `LineTokenizer.Load`, sets the theme's default color, then colors the viewport;
  - it keeps the set of colored lines, and shifts it when lines are inserted or removed; (➕
    every color set raises UI Automation events (Task 7), so it never sets a color the text
    already shows: `ShownColorTracker` keeps the colors each line shows, the text an edit
    inserted as unknown, and coloring a line sets only the stretches that differ. Typing a letter
    inside a word sets one run; scrolling back to colored lines sets none. `AppliedRunCount`
    counts the runs set, for the tests.)
  - on `TextChanged` it gets the change, applies it to the tokenizer, colors the changed lines that
    fall inside the viewport, and marks the changed lines outside it as not colored;
  - on `Idle`, `SizeChanged`, `MouseWheel` and `KeyDown` it checks the viewport and colors lines
    that came into view and aren't colored;
  - it ignores `TextChanged` while `TomColorizer.Apply` runs, if Task 6 found that it's raised.
    (➕ Task 7: `TomColorizer` turns `ENM_CHANGE` off while coloring, so it isn't raised any more.)
- [x] Measure how long `Load` takes on 5,000 lines in a Release build. If it's over 300 ms, color
  the viewport first and tokenize the rest in steps on `Idle`, and record that in
  `docs/spikes/coloring.md`. (➕ Over for all four: 437 to 1,498 ms. `LineTokenizer.LoadLines`
  finds the lines without tokenizing, `GetRuns` tokenizes as far as asked, and the controller
  calls `TokenizeFor` 8 ms at a time on `Idle`, asking for more idle time until done.)
- [x] GUI tests (fixed frame size, a few hundred lines from `SampleSources`): after loading, the
  first visible lines are colored; after scrolling down with `ShowPosition`, the newly visible lines
  are colored
- [x] GUI tests, the comment cases: typing `/*` on a visible line near the top colors the visible
  lines after it as comment; scrolling to the bottom afterwards shows those lines colored as
  comment; typing the closing `*/` restores the following lines, including ones scrolled to
  afterwards
- [x] validation commands pass
- ⚠️ Found on the way: right after the text changes, RichEdit's `EM_LINEINDEX` gives -1 for a
  line it hasn't laid out yet, the first time it's asked, so wxWidgets' `XYToPosition`
  (`PositionFromColumnAndLine`) does too. The controller doesn't use it; the tests find line
  starts from the text. Recorded in `docs/spikes/coloring.md`.

### Task 9: Make the spike window usable and the smoke run color for real

#### Files
- Modify: `src/Punctum/Ui/SpikeWindow.cs`, `src/Punctum/Smoke.cs`, `src/Punctum/Program.cs`
- Modify: `tests/Punctum.Tests/Ui/SpikeWindowTests.cs`, `tests/Punctum.Tests/SmokeTests.cs`
- ➕ Also modified: `src/Punctum/Coloring/ColoringController.cs` (`LastColoringTime` and a
  `Colored` event, for the status bar) and `docs/spikes/coloring.md` (the window check under AOT)

#### Steps
- [x] `SpikeWindow` menus: File → Open (Ctrl+O) loads a file with coloring; View → Dark Theme
  switches between Light+ and Dark+, re-coloring, setting the default color through
  `TomColorizer.SetDefaultColor`, and the background through `BackgroundColor`; View → Coloring
  turns coloring off and on. Every label goes through `_()`. (➕ For the manual JAWS and NVDA
  check: File also has Exit (Alt+F4); every menu and item has a mnemonic and every item shows its
  shortcut (Dark Theme Ctrl+Shift+D, Coloring Ctrl+Shift+C), so no `Window.Accelerators` were
  needed. The editor gets the focus when the window is shown (`ShowWithEditorFocused`) and after a
  file opens or the Open dialog is cancelled. Switching the theme or coloring starts a new
  controller on the same text, which leaves the text, the selection, the undo history and the
  modified flag alone. A file whose extension has no grammar stays in the theme's default color.
  The title names the open file.)
- [x] The status bar shows the last coloring time in milliseconds. (➕ "Colored in 2.4 ms.": from
  loading, an edit or a look at the view, through tokenizing, to the last color set; a look at
  the view that set nothing doesn't change it. It's wxWidgets' native status bar, which JAWS reads
  with Insert+Page Down and NVDA with Insert+End, and it says "Coloring is off." or "This kind of
  file has no coloring." when that's so.)
- [x] ➕ (Done in Task 10.) The status bar changes only when the text is colored from the start:
  the window opens, a file is opened, the theme or coloring is switched. Not after a keystroke or
  a scroll: a screen reader may announce the status bar's change, which would spoil the manual
  JAWS and NVDA check of coloring. `--measure-coloring` times each keystroke instead. The
  controller's `Colored` event went with it, and `LastColoringTime` became `LastColoring`, a
  `ColoringTimes` that also says where the time went (Task 10).
- [x] `--smoke` now runs inside `Application.Run`, as WxKit's `samples/csharp/Editor/Program.cs`
  does: after the tokenizer checks from Task 3, it shows `SpikeWindow` with a short C# sample, lets
  the controller color it, reads one keyword's color back through TOM, checks it against the
  theme, closes the window, and exits 0 (or 1 with the failure file). This is what proves the COM
  source generator and the TOM vtables work in the published build, under Native AOT if it's kept.
  If the TOM interop fails only under AOT, drop AOT as Task 3 describes and record it. (➕ It
  passes under Native AOT, so AOT stays. It also checks the line still inside the comment.)
- [x] GUI tests: switching the theme changes the colors, the default color and the background;
  turning coloring off leaves the text in the default color; the smoke run's window check returns 0
- [x] validation commands pass, including `./scripts/Test-Publish.ps1`

⚠️ The spike window's editor has no label and no accessible name, so screen readers announce an
unnamed document: a spike shortcut. CLAUDE.md's label rule applies from Phase 1's editor, which
is named through MSAA's Dynamic Annotation, since wxWidgets' `SetAccessibleName` turns RichEdit's
role into a client area (`docs/spikes/coloring.md`). ➕ After the review of the spike, the status
bar also names the theme ("Light+, colored in 2.4 ms."), since switching it by its shortcut says
nothing else, and the title changes before the opened file is shown and colored.

### Task 10: Measure against the budgets

#### Files
- Create: `src/Punctum/Measuring/ColoringMeasurer.cs`,
  `src/Punctum/Measuring/ColoringMeasurements.cs`,
  `src/Punctum/Measuring/MeasurementsJsonContext.cs`, `scripts/Measure-Coloring.ps1`
- Modify: `src/Punctum/Program.cs`
- Create: `tests/Punctum.Tests/Measuring/ColoringMeasurerTests.cs`
- ➕ Also created, one type per file: `src/Punctum/Measuring/SampleMeasurements.cs` (one language
  and range mode), `TimingSeries.cs` (a repeated timing and where its time went),
  `Percentiles.cs`, `MeasuringOptions.cs` (what a run measures, so the test can run a short one),
  and `src/Punctum/Coloring/ColoringTimes.cs` (the controller's time breakdown)
- ➕ Also modified: `src/Punctum/Coloring/ColoringController.cs` (`LastColoring`,
  `LoadTokenizedIn`, `ColorVisibleLines` returning its times), `src/Punctum/Ui/SpikeWindow.cs`
  (`RangeMode`, and the status bar, see Task 9), `src/Punctum/Utils/Constants/CommandLine.cs` and
  `RichEdit.cs` (`EM_SCROLL`, `SB_PAGEDOWN`), and the tests of the controller and the window

#### Steps
- [x] `ColoringMeasurer`, reached with `--measure-coloring --out <file>`: for each language and each
  `RangeMode`, opens a 5,000-line sample from `SampleSources` in a real `SpikeWindow` and records:
  - open to viewport colored;
  - the full `Load` time;
  - keystroke to colored: 200 characters written with `WriteText` (so `TextChanged` fires as from the
    keyboard) at the start, middle and end of the file, timed from the write to the end of `Apply`,
    as the 50th and 95th percentiles;
  - typing `/*` near the top, which re-tokenizes to the end of the file, and the closing `*/`;
  - Page Down to colored: 20 scrolls by a screen, timed until the new lines are colored.
  (➕ Task 8 tokenizes only up to the view on opening, so "open to viewport colored" is the
  window's `ShowText` until the view and its margin are colored, with the grammar already loaded;
  the full `Load` is `LineTokenizer.Load` of the whole file, warm, outside the window; and a third
  number, ➕ open to every line tokenized in steps while idle, is the controller's
  `LoadTokenizedIn`. Keystrokes, comments and Page Down start once every line is tokenized. The
  keystrokes go at the end of a code line near the top, in the middle and in the last block,
  typing text with no quote or slash, so no state changes. The samples' blocks close their
  comments within about 50 lines, so `/*` there runs only to the next `*/`; ➕ the same is
  measured in the sample with its block comments made line comments, where it runs to the end of
  the file. Each `/*` is typed at the start of the line and closed with `*/` at its end, five
  times, and the number of lines tokenized again is recorded. Page Down is `EM_SCROLL` with
  `SB_PAGEDOWN`, timed through `ColorVisibleLines`, as the idle time after it would color.)
- [x] ➕ For keystroke to colored and Page Down to colored, also record where the time went: reading
  `Value` and `TextChangeTracker.Update`, tokenizing (`LineTokenizer`), and the TOM calls
  (`TomColorizer.Apply`), each as the 50th and 95th percentiles, plus the number of runs set. This
  shows how much of the time is .NET's own and how much is RichEdit and Oniguruma, which a C++
  build would spend too, to decide whether a C++ comparison spike is worth doing. (➕ The
  controller's `ColoringTimes`, its own total included: a keystroke's or a scroll's time less the
  controller's is RichEdit taking the write or the scroll, and the controller's less its parts is
  its own bookkeeping.)
- [x] `ColoringMeasurements` records, serialized through `MeasurementsJsonContext`, a
  `JsonSerializerContext` (reflection-based JSON fails an AOT build, and is slower anyway).
- [x] `scripts/Measure-Coloring.ps1`: runs `./scripts/Test-Publish.ps1`, then the published executable
  with `--measure-coloring --out artifacts/measurements.json`, and prints a readable summary
  against the budgets. (➕ Page Down has no budget of its own; it's printed without a verdict.)
- [x] tests: a short measurement run (one language, one `RangeMode`, a few keystrokes) produces JSON
  with every field filled, and it round-trips through `MeasurementsJsonContext`
- [x] ➕ Task 9's status bar changes only on loading (see Task 9), and its tests check that typing
  and scrolling leave it alone
- [x] validation commands pass, including `./scripts/Test-Publish.ps1` and
  `./scripts/Measure-Coloring.ps1`

### Task 11: Record the results and the verdict

#### Files
- Modify: `docs/spikes/coloring.md`
- Modify: `src/Punctum/Coloring/Tom/TomColorizer.cs`, `src/Punctum/Coloring/Tom/RangeMode.cs`,
  and the tests that use `RangeMode`, if one way is removed
- ➕ Also created: `src/Punctum/Measuring/KeystrokeMethod.cs` and `KeystrokeMeasurements.cs` (the
  keystrokes of a sample, once per way of typing); also modified: `ColoringMeasurer.cs`,
  `SampleMeasurements.cs`, `MeasuringOptions.cs`, `Coloring/Tom/NativeMethods.cs` (`SendMessage`
  with a string), `Utils/Constants/RichEdit.cs` (`WM_CHAR`, `EM_REPLACESEL`),
  `scripts/Measure-Coloring.ps1` and `ColoringMeasurerTests.cs`

#### Steps
- [x] Run `./scripts/Measure-Coloring.ps1` on the published build and put the numbers in
  `docs/spikes/coloring.md`, each language against each budget, with the machine described (CPU,
  Windows build) so later runs compare fairly. (➕ Run twice, before and after removing a
  `RangeMode`; the second run's numbers with the first's beside them. ➕ The opening time is now
  split into the controller's parts too. ➕ Found on the way: once a UI Automation client has
  reached the control, even with `AutomationElement.FromHandle` alone, every color set costs 0.6
  to 5 ms instead of about 5 µs, and stays so; it hit the first sample of both runs, most likely
  through JAWS. Recorded with the diagnostic, kept out of the repository, and a status bar step
  for the manual check.)
- [x] Keep the faster `RangeMode` and remove the other with its tests, or keep both if they're within
  10% of each other, and record which and why. (➕ The moved range, 2 to 7 times as fast with many
  runs. With one way left, `RangeMode.cs` is deleted, `TomColorizer.Apply`, `ColoringController`,
  `SpikeWindow` and the measurer lose their mode, and the tests that ran both ways run once.)
- [x] If typing `/*` misses the 16 ms budget, record by how much and the option for Phase 1:
  tokenize through the viewport at once and the rest on `Idle`.
- [x] Write the Native AOT verdict and the TextMate or tree-sitter verdict from Task 3 and these
  numbers.
- [x] Write the measured part of the RichEdit or Scintilla verdict, from the timings, Task 6's
  clean-control tests and Task 7's silence tests. If a budget is missed, say by how much and what
  was tried.
- [x] ➕ Since Task 7 found coloring is not silent, the verdict lists the user's fallbacks in order,
  each with what it would take: (1) RichEdit as it is, if JAWS and NVDA ignore the events; (2)
  RichEdit with JAWS scripts and an NVDA app module for `punctum.exe` that filter the events
  coloring raises, naming exactly which events each must filter (from Task 7's counts) and the
  risk the caret recreation leaves; (3) coloring beyond the edited line delayed until typing
  pauses, so bursts of events never land between a keystroke and its echo, using Task 10's
  timings; (4) Scintilla; (5) coloring off as a setting, the last resort, because it breaks
  collaboration between blind and sighted people reading the same code.
- [x] ➕ Write the time breakdown from Task 10 (.NET's own share against RichEdit's and
  Oniguruma's), and say whether a C++ comparison spike (TOM from C++, and tree-sitter's C API for
  tokenizing) would be likely to change any decision.
- [x] ➕ Task 10 found keystroke to colored at 15 to 50 ms at the 95th percentile, of which the
  controller is only 3 to 7 ms; the rest is the control taking WxKit's `WriteText`, which real
  typing doesn't go through (RichEdit handles `WM_CHAR` itself). Read how wxMSW implements
  `WriteText` for a Rich2 control (`src/msw/textctrl.cpp`), measure keystrokes sent as `WM_CHAR`
  to the control's window and as `EM_REPLACESEL` against `WriteText` in the same run, report
  each, and judge the budget on the one that matches real typing, saying why. If wx's `WriteText`
  is much slower than RichEdit's own path, report it upstream as a performance issue, with
  numbers. (Measured: `WriteText` costs what `EM_REPLACESEL` costs, so wxWidgets adds nothing and
  there's nothing to report; `WM_CHAR` is faster in the tail, RichEdit's own difference, and the
  budget is judged on it. `KeystrokeMethod` measures every keystroke all three ways.)
- [x] ➕ JAWS (`jfw.exe`) was running during Task 10's measurements and these. Task 7 found that
  RichEdit raises UI Automation events while a client listens, so RichEdit's share of the timings
  includes that cost: record that the numbers were taken with JAWS running.
- [x] Add the "JAWS and NVDA" section for the manual check, with the steps from Post-completion and
  a blank result for each, for the user to fill in.
- [x] validation commands pass

### ➕ Task 12: Refuse RichEdit's own UI Automation provider

Task 7 and Task 11 found that RichEdit's own UI Automation provider makes coloring noisy (text and
value changes for every color run) and slow (0.6 to 5 ms for each color set instead of about
5 µs, once any UI Automation client touches the control). The user is blind and JAWS is always
running: the timings with JAWS running are the real case, and the numbers with no client are the
reference for a sighted user.

#### Files
- Create: `src/Punctum/Coloring/UiaProviderBlocker.cs` (or a name that fits the code), constants
  in `Utils/Constants` (`WM_GETOBJECT`, `UiaRootObjectId`)
- Modify: `src/Punctum/Coloring/ColoringController.cs` or `src/Punctum/Ui/SpikeWindow.cs`,
  `tests/Punctum.Tests/Accessibility/ColoringSilenceTests.cs`, `docs/spikes/coloring.md`
- ➕ As done: `UiaProviderBlocker` in `Coloring`, attached in `SpikeWindow`; constants in
  `Utils/Constants/WindowMessage.cs` (`WM_GETOBJECT`, `WM_NCDESTROY`) and `ObjectId.cs`
  (`OBJID_CLIENT`, `UiaRootObjectId`); the comctl32 imports in `Coloring/Tom/NativeMethods.cs`;
  tests in `tests/Punctum.Tests/Coloring/UiaProviderBlockerTests.cs`, with
  `Accessibility/MsaaReader.cs` and `MsaaObject.cs` (MSAA role, name and value) and
  `AccessibleObjectFromWindow` in the tests' `NativeMethods.cs`; comments in `ColoringController`
  and `TomColorizer`

#### Steps
- [x] Subclass the editor's HWND (`SetWindowSubclass` from comctl32, through `LibraryImport` and an
  `UnmanagedCallersOnly` callback, so it works under Native AOT) and answer `WM_GETOBJECT` with
  `lParam` `UiaRootObjectId` (-25) with 0, so RichEdit's own provider is never handed out and UI
  Automation clients use a proxy instead (➕ UI Automation's own RichEdit proxy, not an MSAA-based
  one). Pass every other message on, including `WM_GETOBJECT` for `OBJID_CLIENT`. Remove the
  subclass before the control is destroyed. Check the constants against `WinUser.h` and
  `UIAutomationCoreApi.h`. (Checked against SDK 10.0.26100.0; the subclass removes itself on
  `WM_NCDESTROY`, and only `lParam`'s low 32 bits are compared. Works under Native AOT: the smoke
  run passes.)
- [x] Find out what a UI Automation client then sees: the element's control type, name, Value and
  Text patterns, and whether typing still raises a text change or value change through the proxy.
  Record it. If the proxy gives a client much less than RichEdit's own provider (for example no
  Text pattern), say so plainly: that would cost Narrator and any UI Automation-based screen reader.
  (UI Automation's own RichEdit proxy: still a document with Text, Text2, Value, Scroll and
  LegacyIAccessible, but typing raises no text change and no value change, only a text selection
  change, and the Value pattern stops at 4,095 characters. Recorded as Narrator's loss.)
- [x] Re-run the silence tests with the provider refused. If coloring is then silent on both
  channels, take `Skip` off them; the control tests must still prove that typing is heard.
  (Silent on both, `Skip` taken off. Typing is heard as the caret moving and a text selection
  change; with RichEdit's own provider handed back for a test, the recorders hear typing and the
  same coloring. The caret is still recreated once per `Apply`, RichEdit's own.)
- [x] Re-run `./scripts/Measure-Coloring.ps1` with JAWS running and record the numbers beside
  Task 11's, before and after, for each language. Also measure the cost of one color set after a UI
  Automation client has reached the control, with and without the provider refused. (One color
  after a client: 0.6 to 0.8 ms with RichEdit's own provider, about 5 µs refused. JAWS reached
  the provider in some of Task 11's runs but in none of this task's measurement runs, so their
  before and after agree within the noise.)
- [x] Check that MSAA still reports the editor's role, name, value and caret (`AccessibilityInfo.Of`
  and the WinEvent recorder), since JAWS and NVDA read RichEdit through MSAA and TOM.
- [x] Update the verdict in `docs/spikes/coloring.md`: whether refusing the provider makes RichEdit
  silent and fast with JAWS running, what it costs UI Automation clients, and how it changes the
  order of fallbacks. Add to the manual check: JAWS and NVDA read the editor normally with the
  provider refused, and Narrator still reads it.
- [x] If refusing the provider doesn't help, remove the subclass again, keep the findings and the
  numbers, and say so in the verdict. (Not needed: it helps, and the subclass stays.)
- [x] validation commands pass

### Task 13: Add scroll events to WxKit upstream

#### Files
- In the WxKit repository (see Reference repositories), not this one: the generator tweak that
  names events, and a test in `tests/WxKit.Tests`

#### Steps
- [x] In the WxKit repository, update `master` from the `main` remote (`trypsynth/wxkit`) and create
  a branch `scroll-win-events` from it. Follow WxKit's own conventions and
  `docs/design/generator.md` for how events are named.
- [x] Name the `wxEVT_SCROLLWIN_*` event types, already generated with `ScrollWinEvent`, as C#
  events on `Window`, the way WxKit names its other window events. (➕ `AddEvent` on `wxWindow` in
  `Tweaks/Windows.cs`, under the names `ScrolledWindow` already had, `ScrollWinLineDown` and the
  rest, so `ScrolledWindow` inherits them; their event types lose the `ScrolledWindow` prefix, a
  rename the pull request and the 0.2.0-preview.4 notes list.)
- [x] WxKit GUI test: scrolling a `MultiLine | Rich2` `TextCtrl` raises the event. Find out which
  kinds of scrolling raise it on Windows (scroll bar, `EM_LINESCROLL`, mouse wheel, keyboard), and
  say so in the event's doc comment: a native control that scrolls itself may not raise it for all
  of them. (➕ Scroll bar clicks, the thumb, `ScrollLines`, `ScrollPages` and `AppendText` raise
  them; the keyboard, the mouse wheel, `ShowPosition`, `EM_LINESCROLL` and `EM_SCROLL` don't; a
  handler must call `Skip` for the control to scroll. Tests in `EventTests`, and a real click on
  the scroll bar's arrow in `InputTests`.)
- [x] WxKit's own build and tests pass; push the branch to `origin` (`Oire/wxkit`) and open a pull
  request from `Oire:scroll-win-events` to `trypsynth/wxkit` `master` with `gh pr create`.
  (https://github.com/trypsynth/wxkit/pull/31)
- [x] In `docs/spikes/coloring.md`, record the pull request's link and which kinds of scrolling
  raise the event. The spike keeps its `Idle`, `SizeChanged`, `MouseWheel` and `KeyDown` checks:
  it uses WxKit from nuget.org, and Phase 1 adopts the events once a WxKit release has them.
- [x] validation commands pass

### Task 14: Update documentation

#### Steps
- [x] README: how to build, run, publish with `./scripts/Test-Publish.ps1`, and measure.
  (Also what's needed to publish, the spike window's menus, and testing.)
- [x] CLAUDE.md: the coloring rules a later agent needs (TOM only, never the selection, including
  the default color; undo suspended; the modified flag restored; COM objects released at once;
  `TextChanged` during coloring), the TOM vtable gotcha, the GUI test rules from Development
  approach, that silence is checked on both WinEvents and UI Automation (and the UI Automation
  client never runs on the GUI thread), and that `docs/spikes/coloring.md` holds the verdict.
  (➕ Also the rule from Task 12: `UiaProviderBlocker` refuses RichEdit's own UI Automation
  provider on every RichEdit editor, and why; that GUI tests and measurements on the developer's
  machine run with JAWS running, the real case, while CI has no screen reader; RichEdit's lazy
  layout; and `./scripts/Test-Publish.ps1` and `./scripts/Measure-Coloring.ps1` under Validation.)
- [x] validation commands pass (the measurements not run again: documentation only)

## Technical details

### Windows messages and constants

These live in `Oire.Punctum.Utils.Constants`, as Ondine's and Sic's constants do: `RichEdit`
(the `EM_*` messages), `Tom` (`tomSuspend`, `tomResume` and the IIDs, as `const string` so
`[Guid]` attributes can use them) and `WinEvent` (the events and `OBJID_CARET`, which only the
tests use, through `InternalsVisibleTo`). ➕ Also `CommandLine` (Task 3), `WindowMessage` and
`ObjectId` (Task 12); after the review of the spike, `Tom` became `TextObjectModel` (`Tom` is
also the `Coloring.Tom` namespace, which C# resolves first there), `OBJID_CARET` moved to
`ObjectId.Caret` and `WM_CHAR` to `WindowMessage`, and `ControlText.LineBreak` holds the `\n` the
control's text is split at. Names are PascalCase, as Ondine's are, and each doc
comment gives the Win32 name and the header it comes from.

- `EM_GETOLEINTERFACE` = `WM_USER + 60` (0x043C); `lParam` receives an `IRichEditOle*`, already
  AddRef'd, so it must be released.
- `EM_GETFIRSTVISIBLELINE` = 0x00CE; `EM_CHARFROMPOS` = 0x00D7 (RichEdit takes a `POINTL*` in
  `lParam`); `EM_EXLINEFROMCHAR` = `WM_USER + 54` (0x0436, character index in `lParam`);
  `EM_LINESCROLL` = 0x00B6; `EM_GETMODIFY` = 0x00B8; `EM_SETMODIFY` = 0x00B9.
- `tomSuspend` = -9999995 and `tomResume` = -9999994, passed to `ITextDocument::Undo`.
- IIDs: `ITextDocument` 8CC497C0-A1DF-11CE-8098-00AA0047BE5D; `ITextRange`
  8CC497C2-A1DF-11CE-8098-00AA0047BE5D; `ITextFont` 8CC497C3-A1DF-11CE-8098-00AA0047BE5D.
- WinEvents for the silence tests: `EVENT_OBJECT_VALUECHANGE` (0x800E), `EVENT_OBJECT_SELECTION`
  (0x8006), `EVENT_OBJECT_TEXTSELECTIONCHANGED` (0x8014), `EVENT_OBJECT_LOCATIONCHANGE` (0x800B) for
  the caret (`OBJID_CARET`, -8), `EVENT_OBJECT_CONTENTSCROLLED` (0x8015).
- UI Automation events for the silence tests, as the managed client names them:
  `TextPattern.TextChangedEvent` (`UIA_Text_TextChangedEventId`, 20015),
  `TextPattern.TextSelectionChangedEvent` (`UIA_Text_TextSelectionChangedEventId`, 20014), and
  property changes of `ValuePattern.ValueProperty` (`UIA_ValueValuePropertyId`, 30045). Check them
  against `UIAutomationClient.h`.
- Check every value against `richedit.h`, `richole.h`, `tom.h` and `WinUser.h` in the installed
  Windows SDK before relying on it.

### Declaring the interfaces

The source generator builds vtables in declaration order, so a missing or misplaced method calls the
wrong slot and crashes, or worse, silently does something else. Copy the method order from `tom.h`.

- `ITextDocument`: `IDispatch`'s four methods, then `GetName`, `GetSelection`, `GetStoryCount`,
  `GetStoryRanges`, `GetSaved`, `SetSaved`, `GetDefaultTabStop`, `SetDefaultTabStop`, `New`, `Open`,
  `Save`, `Freeze`, `Unfreeze`, `BeginEditCollection`, `EndEditCollection`, `Undo`, `Redo`, `Range`,
  `RangeFromPoint`.
- `ITextRange`: `GetFont` comes well before `SetRange`; every slot before and between them is a
  placeholder.
- `ITextFont`: `GetForeColor` and `SetForeColor` (`put_ForeColor`), with every earlier slot a
  placeholder. Colors are `COLORREF` passed as `int`.

### Flow for one keystroke

1. The user types; RichEdit changes; wx raises `TextChanged`.
2. `ColoringController` reads `Value` and gives it to `TextChangeTracker.Update`, which returns the
   `TextChange`.
3. `LineTokenizer.Apply(change, value)` shifts its line entries, re-tokenizes from the changed line
   until the state settles, and returns the changed lines.
4. The controller compares the changed lines in view with what they show
   (`ShownColorTracker`), sets only the stretches that differ through `TomColorizer.Apply`, and
   marks the changed lines outside the view as not colored. (➕ Since Task 8; the rest of the file
   is tokenized lazily, and lines not yet tokenized when asked for at once.)
5. Reading `Value` copies the whole text on every keystroke; Task 10 measures whether that matters
   at 5,000 lines.

### Spike results file

`docs/spikes/coloring.md` sections: TextMateSharp and Native AOT; whether a Kotlin grammar is
bundled; tokenizer timings; TOM timings (per `RangeMode` until Task 11 kept the moved range);
WinEvents and UI Automation events raised during coloring (Tasks 6 and 7); budgets met or missed per
language; verdict TextMate or tree-sitter; verdict RichEdit or Scintilla; JAWS and NVDA results
(filled in by the user).

## Post-completion

- **JAWS, NVDA and Narrator check, by the user**: the steps in `docs/spikes/coloring.md`, "JAWS
  and NVDA" (they include the status-bar timing, the caret after coloring, typing echo and undo
  without RichEdit's own UI Automation provider, and Narrator with that provider refused).
- Record the results in `docs/spikes/coloring.md`, then decide RichEdit or Scintilla. If it's
  Scintilla, the Phase 1 plan starts with making `StyledTextCtrl` read well with screen readers.
- Tick Phase 0 in `docs/plans/000-master-plan.md`, and change later phases if the verdict changes
  them.
- The repository is local only. Creating it on GitHub (`Oire/punctum`, private until the first
  release) is the user's call; CI only runs once it exists.
- Before the repository goes public, replace or qualify the references to Ondine in `docs/plans`
  (Ondine is private, and CLAUDE.md keeps private repositories out of committed files), or record
  in CLAUDE.md that `docs/plans` is exempt.
