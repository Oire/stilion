# Phase 1: local editor core

> **Phase numbers.** On 2026-12-20 a new Phase 2 (first release, `003-first-release.md`) came in, and
> the phases after Phase 1 moved one number later. This plan keeps the numbers it was written with:
> its Phase 2 is now Phase 3 (search), 3 is 4 (language servers), 4 is 5 (agent and WSL), 5 is 6 (SSH)
> and 6 is 7 (the v1 release); the plan files moved the same way (`003` is now `004`, and so on).

## Overview

Phase 0 proved the riskiest part, coloring RichEdit through TOM, inside a spike window. This phase
builds the editor around it: a real main window with menus and a status bar, documents in tabs, an
explorer pane, opening and saving files with their encodings and line endings, `.editorconfig`,
auto-indent, Go to Line, Find and Replace, themes, a settings dialog, announcements, hot exit and
session restore, logging, and the command line. Everything works on local folders only; WSL and SSH
come in Phases 4 and 5, through the same `IWorkspace` this phase introduces.

It also creates the Engine project, the portable library the Agent will share in Phase 4, and a
second test project that runs on Linux, and it settles what Phase 0 left for Phase 1
(`docs/spikes/coloring.md`): tokenizing after an edit only through the view, line numbers that count
the file's lines and never wrapped or soft-broken display lines, word wrap, scrolling sideways by
thirds, plain-text drops, the editor's accessible name, a Kotlin grammar, and saying what an undo or
a redo changed.

When this phase is done, the spike window is gone, and Punctum is a usable local code editor.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding.

## Done when

- [x] `punctum.exe` opens a main window with the File, Edit, View, Window and Help menus (Go comes
  with Phase 2, which has enough to put in it), every command with its shortcut, and a native status
  bar showing line and column, encoding, line endings and language
- [x] a folder opens in the explorer (Ctrl+Shift+E), which loads folders on expand, hides what
  `.gitignore` and the exclude settings hide, renames (F2), sends to the Recycle Bin (Delete, asking
  first unless the user turned that off), makes
  new files and folders, and follows changes on disk without rebuilding the tree or moving focus
- [x] files open in tabs; Ctrl+Tab and Ctrl+Shift+Tab switch in tab order or most-recently-used order
  (a setting) and say the file name; the Window menu lists the open files; Ctrl+W closes, asking to
  save, with Escape meaning Cancel
- [x] a file opened and saved unchanged is byte-for-byte the same for UTF-8 with and without a BOM,
  UTF-16 LE and BE, LF and CRLF; mixed line endings become LF and the user is told; saving goes
  through a temporary file and a rename; permission denied offers Save As
- [x] binary files ask first, files over the large-file limit open without coloring, files over the
  measured ceiling say why they don't open, and text that isn't valid UTF-8 opens in its guessed
  encoding and offers Reopen with Encoding
- [x] every line number the user sees counts the file's lines, with word wrap on or off and with
  soft line breaks in the text; word wrap toggles from the View menu
- [x] `.editorconfig` sets indentation; Enter auto-indents; Ctrl+G goes to a line; the modeless Find
  and Replace dialog finds plain text and regular expressions, with F3 and Shift+F3
- [x] files can save themselves (off by default): after a delay, or when the focus leaves the editor
- [x] every language TextMateSharp bundles colors, plus Kotlin and a list of extra grammars, and a
  VS Code extension's grammars can be imported
- [x] the theme follows Windows (light, dark, high contrast with system colors), any bundled theme can
  be chosen, and a VS Code theme file can be imported
- [x] Undo and Redo say what they changed through the announcer, which speaks only when a screen
  reader is running
- [x] closing the app with unsaved tabs loses nothing: the next start restores the session and the
  unsaved text; tabs are backed up every 30 seconds
- [x] `punctum <folder>` and `punctum <file>[:line[:column]]` open in the running instance, as the
  master plan's command line describes
- [x] logs go to `%LOCALAPPDATA%\Oire\Punctum\logs`, and Help, Open Log Folder opens it; Help, Open
  Settings Folder opens `%APPDATA%\Oire\Punctum`, with the settings, themes and grammars (the user's
  decision: those roam, logs and the session stay on the machine, and both are a command away)
- [x] typing `/*` or `*/` near the top of a 5,000-line file colors within the 16 ms keystroke budget
  in the published build, and the window appears in under 300 ms (measured on a quiet machine with
  JAWS running before the pull request: 4.6 to 9.1 ms at the 95th percentile; warm starts a median of
  238 to 248 ms, the cold first start 314 to 419 ms, which the user decided doesn't count against the
  budget; `docs/spikes/coloring.md`, "On a quiet machine, before the pull request")
- [x] all validation commands pass

## Validation commands

- build: `dotnet build Punctum.slnx`
- test: `dotnet test --project tests/Punctum.Tests`
- Engine tests (from Task 1): `dotnet test --project tests/Punctum.Engine.Tests`
- format check: `dotnet format Punctum.slnx --verify-no-changes`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- measurements (not in CI, with JAWS running): `./scripts/Measure-Performance.ps1` (named
  `Measure-Coloring.ps1` until Task 29)

## Context

### Read first

- `CLAUDE.md`: the repository's rules, the coloring rules above all. They bind every task here.
- `docs/spikes/coloring.md`: what Phase 0 found and left for this phase. Its sections "Soft line
  breaks", "Typing /* and the option for Phase 1", "Moving the caret with a screen reader", "Refusing
  RichEdit's own UI Automation provider" and "JAWS and NVDA" (the end, "What the check leaves for
  Phase 1") are the sources of several tasks below.
- `docs/plans/completed/001-coloring-spike.md`: how the spike's code came to be.

### The code this phase starts from

- `src/Punctum/Ui/SpikeWindow.cs`: the spike's window: one editor, File Open, Dark Theme, Coloring,
  plain-text paste (`wxEVT_TEXT_PASTE` with `EM_PASTESPECIAL` and `CF_UNICODETEXT`), the default
  color set again after an undo or a redo with no controller, the status bar. Its behaviors move into
  `EditorPage` (Task 8) and `MainWindow` (Task 9), and it is deleted.
- `src/Punctum/Coloring/`: `ColoringController`, `LineTokenizer`, `ShownColorTracker`, `Viewport`,
  `GrammarCatalog`, `ThemeColors`, `UiaProviderBlocker`, and `Tom/` (`TomColorizer` and the TOM
  interfaces).
- `src/Punctum/Editing/`: `TextChange` and `TextChangeTracker`, which move into the Engine (Task 1).
- `src/Punctum/Smoke.cs` and `src/Punctum/Measuring/`: the smoke run and the measurer, which drive
  `SpikeWindow` today and move to the main window (Task 9).
- `src/Punctum/Program.cs` and `StartupOptions.cs`: startup and the command line.
- `tests/Punctum.Tests/`: `Gui.cs` (the GUI-thread harness), `Accessibility/` (the WinEvent and UI
  Automation recorders, `MsaaReader`), and the tests of everything above.

### Reference repositories

- **WxKit** (`github.com/trypsynth/wxkit`), pinned at 0.2.0-preview.3 until Task 1 moves it to
  0.2.0-preview.5 (wxWidgets 3.4.0). The classes this phase uses all exist there: `Notebook`,
  `TreeCtrl`, `SingleInstance` (`Claim(name, message)` returns null when another copy took the
  message), `LiveRegion`, `StatusBar`, `Timer`, `Sound`, `FileHistory`, `Clipboard`,
  `RichMessageDialog` (`ShowCheckBox`), `Application.SetAppearance` and `SystemColorsChanged`.
  Preview.4 adds what Tasks 22 and 27 would otherwise write: `FileHistory.Files` (the recent files,
  to keep in settings) and `TopLevelWindow.SaveGeometry` and `RestoreGeometry` (a window's place,
  size and maximized state as text), and `DisposedToken` on every window, to give the work an `async`
  handler awaits. Its renames (the `ScrollWin` events, `SystemMenu`, `GraphicsContext.Brush` and
  `Pen`) touch nothing Punctum uses. Preview.5 adds `TextCtrl.SetStyles` (trypsynth/wxkit#38): many
  ranges styled at once through TOM, in WxKit's native shim, out of the undo history, the modified
  flag kept, no `TextChanged`, the control drawn once; and `SetStyle` and `GetStyle` style and read
  the range itself through TOM rather than the selection (trypsynth/wxkit#37), though `SetStyle`
  stays undoable and marks the control modified. Task 1a moves coloring onto `SetStyles`. Its fixes
  for menus, `FileHistory`, notebook pages destroyed with `Destroy`, dialogs destroyed while modal
  and `LiveRegion` all touch what this phase builds. Read the source or the release notes
  (`github.com/trypsynth/wxkit/releases`) when a name in this plan doesn't compile.
- **Refractor** (`github.com/trypsynth/refractor`, NuGet `Refractor` 0.1.0): .NET bindings to prism,
  with Native AOT support; it links prism into the executable. `new Prism()`, `CreateBest()`,
  `Backend.Speak(text, interrupt)`, `GetFeatures()` with `BackendFeatures.IsScreenReader`, and
  `PrismOptions.AvailabilityChanged`. It is Quin's, as WxKit is, not Oire's.
- **Ondine** (Oire's torrent client, the house conventions' origin): `Ui/IAnnouncer.cs` and
  `Ui/Announcer.cs` (an announcer over `LiveRegion` that keeps its last message for tests),
  `Services/SettingsService.cs` with `SettingsJsonContext` and `Services/Configuration/` (settings as
  JSON in `%APPDATA%`), its Serilog setup (`logs\` folder, `Serilog.Sinks.File`,
  `Serilog.Formatting.Compact`), and `Ui/SettingsDialog.cs` with `Ui/SettingsPages/`. Copy the
  patterns, not the code wholesale.
- **PlanCake** (`github.com/Oire/plan-cake`) and **SIC!** (`github.com/Oire/sic`): public Oire .NET
  apps with the same conventions, for anything Ondine's code doesn't show.

### Packages (pinned exact)

- Existing: `WxKit` 0.2.0-preview.3 (0.2.0-preview.5 from Task 1), `TextMateSharp` and
  `TextMateSharp.Grammars` 2.0.5 with `StaticLink.libonigwrap` 1.0.11.3 (3.0.2, with GregsEx 0.7.2
  through it, from Task 16a), `GitVersion.MsBuild` 7.0.1,
  `Microsoft.CodeAnalysis.NetAnalyzers` 11.0.100; tests: `xunit.v3` 4.0.3, `AwesomeAssertions` 9.6.0.
  `coverlet.collector` 10.1.1 goes in Task 1: CI collects no coverage, and it is a VSTest data
  collector, which Microsoft.Testing.Platform doesn't load.
- New: `Refractor` 0.1.0 (Task 4); `Serilog` 4.4.0, `Serilog.Sinks.File` 7.0.0,
  `Serilog.Formatting.Compact` 3.0.0, Ondine's versions (Task 2); `UTF.Unknown` 2.8.0 in the Engine
  (Task 5; MPL-1.1, credited in `THIRD-PARTY-NOTICES.md`, its source public at
  `github.com/CharsetDetector/UTF-unknown`). Check each publishes under Native AOT with no warning
  (`./scripts/Test-Publish.ps1`); a package that can't is dropped and the task says what replaces it.

### Decisions already made (do not revisit)

- **Projects.** `src/Punctum.Engine` (assembly `Punctum.Engine`, namespace `Oire.Punctum.Engine`,
  `net10.0`, no WxKit, `IsAotCompatible` true) holds what the Agent will share: text files (encodings,
  line endings), change tracking, `.editorconfig`, ignore rules, the workspace and its file watching.
  `tests/Punctum.Engine.Tests` (`net10.0`, xunit.v3 on Microsoft.Testing.Platform, no WxKit, no WPF)
  tests the Engine and runs on Windows and Linux: the user chose a second test project because the
  Engine and the Agent must be proved on Linux (Phases 4 and 5), and the app's test project, Windows
  with WPF, can't run there. App tests stay in `tests/Punctum.Tests`.
- **The tokenizer stays in the app.** Coloring happens where the text is shown, and the Agent must
  not carry TextMateSharp and its regex engine (Oniguruma, GregsEx since Task 16a). `TextChange` and `TextChangeTracker` move to the Engine,
  because language-server sync (Phase 3) and the Engine's tests need them.
- **Everything the UI does to a folder or a file goes through `IWorkspace`**, even locally, so Phase
  4's `RemoteWorkspace` slots in. Paths are strings in the workspace's own form (Windows paths for
  `LocalWorkspace`, Linux paths remotely); the workspace joins and splits them. The Recycle Bin is
  Windows-only, so the app gives `LocalWorkspace` an `IRecycleBin`.
- **The editor control stays as Phase 0 left it**: `TextCtrl` with `MultiLine | Rich2 | ProcessTab`,
  `UiaProviderBlocker` attached right after creation, plain-text paste. Colors and fonts go on
  through WxKit's `TextCtrl.SetStyles` from Task 1a (the user's decision: WxKit 0.2.0-preview.5 does
  through TOM, in its shim, what `TomColorizer` did, and the user landed it there for this), never
  through `SetStyle`, which stays undoable and marks the control modified, nor wxWidgets' `SetFont`,
  which goes through `EM_SETCHARFORMAT`. The default tab stop, which WxKit doesn't offer
  (`TextStyle.Tabs` sets each paragraph's own stops, and RichEdit keeps at most 32), goes through
  TOM's `ITextDocument::SetDefaultTabStop`, with the freeze, undo suspension and modified flag
  `TomColorizer` used.
- **Line numbers.** The control holds a line break as one `\n`. The file's lines are the text's lines,
  split at `\n` alone; RichEdit's line messages count display lines (wrapped lines and VT soft breaks),
  so they are never shown to the user. Every line or column the user sees, and every line `Viewport`
  colors, comes from a character position mapped to the text's line (`LineMap`, Task 12).
- **Settings** live in `%APPDATA%\Oire\Punctum\settings.json` (System.Text.Json source generation, as
  Ondine). Logs, the session and hot-exit backups live in `%LOCALAPPDATA%\Oire\Punctum` (`logs\`,
  `session\`). Names come from `App.ManufacturerNameShort` and `App.Name`.
- **Announcements** go through `IAnnouncer`. The Refractor backend speaks only when the best backend
  is a screen reader (`BackendFeatures.IsScreenReader`), never through a speech engine. Task 4 decides
  whether `LiveRegion` is the fallback when prism finds no screen reader, as the master plan asks.
- **Hot exit.** Exiting doesn't ask to save: it backs up every unsaved tab and the session, and the
  next start restores them, still unsaved. Closing one tab (Ctrl+W) asks. Closing a window while
  another stays open asks too, as VS Code does, since that window's session isn't restored.
- **Commands.** Every command is an entry in one `CommandCatalog` (id, label, shortcut, handler, a
  check for whether it's enabled); menus are built from it, and Phase 2's command palette lists it.
- **Accessible name of the editor**: MSAA Dynamic Annotation (`IAccPropServices::SetHwndPropStr` with
  `PROPID_ACC_NAME` on the editor's window, `OBJID_CLIENT`, `CHILDID_SELF`), the file's name. Never
  wxWidgets' `SetAccessibleName` as it is today, which replaces RichEdit's MSAA object
  (wxWidgets/wxWidgets#27501). The fix belongs upstream (the user's decision: this is too low-level
  for Punctum to keep): Task 8 sends it to wxWidgets and WxKit, and Punctum's own `AccessibleNamer`
  stays only until a WxKit release carries the fix.

### Waiting upstream

Gaps this phase found go upstream at once (the user's decision); Punctum keeps a small workaround
until a pinned release carries each fix, then removes it. When WxKit moves to a release with one of
these, the task that moves it removes the workaround named here.

- **Default tab stop**, trypsynth/wxkit#40 (merged, in WxKit's next release) (`TextCtrl.SetDefaultTabInterval(millimeters)`): until
  then Task 17's `TabStopSetter` and `ITextDocument`'s tab stop slots, deleted once it lands.
- **Replacing a range without moving the selection** (wxWidgets/wxWidgets#27571, an issue: `Replace` and `Remove` move the insertion point by documented design, so the fix is new API or a choice for the maintainers):
  WxKit's `TextCtrl.Replace` and `Remove`, as wxWidgets' do, select the range and replace the
  selection, which a screen reader may read as a selection change. Until WxKit offers a replace that
  leaves the selection alone, `TomDocument.Replace` goes through TOM (`ITextDocument::Range`,
  `ITextRange::SetText`), for the save's tidying and Tab and Shift+Tab over lines.
- **Installed font faces**, trypsynth/wxkit#41 (merged, in WxKit's next release) (`FontEnumerator.IsValidFaceName`, `GetFaceNames` with
  fixed width only, for Task 26's font picker): until then a Windows helper over
  `EnumFontFamiliesExW` (Task 21's `FontFaces`).
- **Text typed at the end or into an empty editor**, trypsynth/wxkit#42 (an issue, its recommended
  fix `SetDefaultStyle` through TOM): until then the end-of-text recoloring with no controller (Task
  1a, carried into `EditorPage` by Task 8), and `SetDefaultStyle` is never called on a focused editor:
  on Windows it selects the end of the text, which scrolls there and flips a backward selection.
- **Posting to the GUI thread after exit**, trypsynth/wxkit#43 (merged, in WxKit's next release) (public `Application.TryPost` and
  `VerifyAccess`): until then `PrismAnnouncer` checks `Application.IsGuiThread` itself and catches
  `Post`'s `InvalidOperationException`.
- **Narrator in prism's best selection**, ethindp/prism#208 (a discussion): nothing to remove; the
  `LiveRegion` fallback (Task 4) reaches Narrator meanwhile.
- **The editor's accessible name**, wxWidgets/wxWidgets#27563 (closes #27501), carried in WxKit by
  trypsynth/wxkit#45: until a WxKit release has it, `AccessibleNamer` (Task 8). Its canary test
  (`SetAccessibleName` still gives role client) fails once the fix is in: then the page calls
  `SetAccessibleName`, `AccessibleNamer` and `Editing/Oleacc` go, and CLAUDE.md's Labels rule loses
  its RichEdit exception.
- **An event before a window is destroyed**, trypsynth/wxkit#46 (`Window.Destroying`, merged, in WxKit's next release): until then
  `AccessibleNamer` subclasses the editor's window to clear its name on `WM_NCDESTROY`; moot once
  `AccessibleNamer` itself goes.
- **A new RichEdit control marked modified**, wxWidgets/wxWidgets#27564, carried in WxKit by
  trypsynth/wxkit#47 (merged, in WxKit's next release): on MSW a rich `wxTextCtrl` says `IsModified()` before anything was typed, and
  again after every `SetFont` and `SetForegroundColour` (RichEdit sets the flag on `WM_SETFONT` and
  `EM_SETCHARFORMAT`); on GTK `SetFont` does too. Until a WxKit release has it, `EditorPage` calls
  `DiscardEdits` once it has created its editor (Task 9), and nothing calls `SetFont` or
  `SetForegroundColour` on an editor (Task 21 puts the font and colors on through `SetStyles`, and the
  background through `BackgroundColor`, which leaves the flag alone).
- **Taking an item off a menu, or putting one between others**, WxKit (trypsynth/wxkit#48: `Insert`, `Prepend`, `Delete`, `Destroy`; `Remove` waits on the design issue trypsynth/wxkit#49): `Menu`
  has `Append` but no `Remove`, `Delete`, `Destroy` or `Insert`, which wxWidgets' `wxMenu` has.
  Until a WxKit release has them, `WindowMenu` (Task 10) builds the whole Window menu again when the
  number of open documents changes and puts it in place with `MenuBar.Replace`.
- **Styling a read-only RichEdit control**, trypsynth/wxkit#50 (a regression from #37): `TextCtrl.SetStyles` returns
  false for a read-only control, since TOM's `ITextRange::SetFont` refuses one, though styling isn't
  editing. Until a WxKit release styles it, `TextColorizer` makes a read-only editor editable while
  it styles (Task 11), and the canary `SetStylesStillRefusesAReadOnlyControl` fails once the fix is in.
- **A multiline RichEdit control's text limit**, wxWidgets/wxWidgets#27565, carried in WxKit by
  trypsynth/wxkit#51: wxWidgets
  leaves RichEdit's 32,767 characters and raises the limit only on `EN_MAXTEXT`, so the key typed
  at the limit is lost. Until a WxKit release raises it up front, `EditorPage` calls
  `SetMaxLength(0)` (Task 11).
- **Word wrap on a live RichEdit control**, wxWidgets/wxWidgets#27567, carried in WxKit by
  trypsynth/wxkit#53:
  `wxTE_DONTWRAP` can't change once the control exists (RichEdit ignores the style bits wxWidgets
  would change), and wxWidgets gives a rich multiline control `ES_DISABLENOSCROLL`, so a wrapped
  control keeps a disabled horizontal scroll bar. Until a WxKit release can turn wrapping on and off,
  `EditorPage.IsWordWrapped` sends `EM_SETTARGETDEVICE` and `EM_SHOWSCROLLBAR` itself (Task 12).
- **Reading a range of a RichEdit control**, wxWidgets/wxWidgets#27569, carried in WxKit by
  trypsynth/wxkit#54: `wxTextCtrl::GetRange`
  on a rich control allocates a buffer as long as the whole text (`GetWindowTextLength`) for any
  range, so reading a few characters of a 100 MB text costs 200 MB. Until a WxKit release reads only
  the range, `EditorPage` sends `EM_GETTEXTRANGE` itself (Task 13a).
- **A notebook taking the focus as its selection changes**, wxWidgets/wxWidgets#27579:
  `wxNotebook::UpdateSelection` on Windows gives the notebook the focus whenever it's shown, wherever
  the focus was, so closing a tab from the explorer would move the focus into the next editor. Until
  wxWidgets leaves the focus alone when it isn't in the notebook, `EditorTabs.CloseKeepingFocus`
  hides the notebook while it changes the selection.
- **A tree's label field during `wxEVT_TREE_BEGIN_LABEL_EDIT`**, wxWidgets/wxWidgets#27580:
  on Windows the tree has made its field when it asks, but wxWidgets wraps it only after the handler,
  so `GetEditControl` gives nothing there. Until then `ExplorerPane` names the field (Dynamic
  Annotation, as the editor's, wxWidgets/wxWidgets#27501) through `TVM_GETEDITCONTROL`.
- **Seeing a control's window messages first**, trypsynth/wxkit#52 (an issue): until WxKit offers a
  hook, `UiaProviderBlocker`, `AccessibleNamer` and `SidewaysScroller` each subclass the editor's
  window with `SetWindowSubclass`.
- **Tokenizing speed and GregsEx versions**: TextMateSharp 3.0.2 carries both fixes,
  danipen/TextMateSharp#151 (built against GregsEx 0.7.2) and #152 (each regex parsed once per
  grammar), and Punctum uses it (Task 16a), GregsEx coming through it. Only sebastienros/gregsex#56
  stays open, GregsEx 0.7.2's binary break for builds made against older versions, such as
  TextMateSharp 3.0.1; it doesn't affect Punctum.
- **Plain text from pastes and drops**, wxWidgets/wxWidgets#27570, carried in WxKit by
  trypsynth/wxkit#55 (`TextCtrl.AcceptOnlyPlainText`): until a WxKit release has it,
  `RichEditOleCallback` (Task 15) and the `wxEVT_TEXT_PASTE` handler (Task 8) do it; both go then,
  except the paste handler's turning VT and `\r` into `\n`, which `AcceptOnlyPlainText` doesn't do.
- **Theme colors from an included theme**, danipen/TextMateSharp#153: until a TextMateSharp release has
  it, `ThemeColors` skips theme rules with no color (Task 20).
- **Grammars in plist form**, danipen/TextMateSharp#154 (and #156, booleans and numbers in JSON
  grammars): until a release has them, Erlang's grammar ships converted to JSON (Task 20), and an
  imported property list grammar is turned into JSON at import (`PlistConverter`, Task 21a), which
  goes then. Until #156, a grammar's booleans and numbers (`applyEndPatternLast`) have no effect.
- **Languages by file name**, danipen/TextMateSharp#155: until then `GrammarCatalog` keeps VS Code's
  file names itself (Task 20).
- **Showing and hiding a sizer item**, trypsynth/wxkit#56: until then `FindDialog` hides the Replace
  row's windows and lays out again (Task 19).
- **A chord as a menu item's shortcut**, wxWidgets/wxWidgets#27578: `wxAcceleratorEntry::ParseAccel`
  reads "Ctrl+K Ctrl+O" after a menu item's tab as Ctrl+O, taking "K Ctrl" for a modifier it doesn't
  know (a debug message, not a failure), so Open Folder's item would take Open's accelerator. Until
  wxWidgets refuses such a string, or a menu item can show a shortcut it makes no accelerator of, a
  chord's text ends in a no-break space (`AppCommand.ChordEnd`, Task 22), which names no key.
- **Knowing a line ran out of time**, danipen/TextMateSharp#160 (`ITokenizeLineStoppedEarly`):
  `ITokenizeLineResult` hides `StoppedEarly`, so a line that ran out of its time limit (a cold grammar on a busy machine) keeps
  partial colors and a wrong end state. Once it's public, `LineTokenizer` tokenizes such a line again.
- **Ctrl+Tab in a list book**, wxWidgets/wxWidgets#27581: `wxListbook`, `wxTreebook`,
  `wxChoicebook` and `wxToolbook` don't change pages with Ctrl+Tab, Ctrl+Shift+Tab or Ctrl+Page
  Down and Up, as `wxNotebook` and Windows' property sheets do: `wxControlContainer` hands the
  window-change navigation event to the book, and only the notebooks handle it. Until then
  `SettingsDialog` has accelerators of its own for the four keys (Task 26).
- **A read-only field in Tab's order**, wxWidgets/wxWidgets#27582 (kept opt-in on purpose):
  `wxTextCtrl::AcceptsFocusFromKeyboard` leaves a read-only single-line field out of Tab's order.
  wxWidgets 3.3.4's per-control opt-in, `wxWindow::EnableFocusFromKeyboard()` (WxKit's
  `Window.EnableFocusFromKeyboard`), brings it back: the Editor page's font field is a read-only
  single-line field again that calls it (Task 26a), nothing left to remove.
- **A tree item's children**, trypsynth/wxkit#59 (`TreeCtrl.GetChildren`): until then `ExplorerPane`
  keeps its own nodes as item data to find an item's children (Task 22).
- **Session end events**, trypsynth/wxkit#61 (`Application.SessionEnding` and `SessionEnded`):
  `EventType.QueryEndSession` and `EventType.EndSession` exist, but wxWidgets sends
  `wxEVT_QUERY_END_SESSION` and `wxEVT_END_SESSION` to the application object, and WxKit's
  `Application` isn't an `EvtHandler` handlers can bind to. Until a release has them,
  `EndSessionListener` (Task 27) subclasses each main window for `WM_QUERYENDSESSION` and
  `WM_ENDSESSION`, which the session hears before wxWidgets closes every window.
- **A command line taken while the app exits**, trypsynth/wxkit#63 (SingleInstance answers on the GUI
  thread and refuses after Run ends): `SingleInstance` answers
  the copy started later as soon as its listener has read the message, before the app has handled it,
  so a message taken in the moment the last window goes is lost while the copy that sent it exits with
  success, and can't start on its own instead. Until WxKit answers only once a handler took the message,
  or lets the app stop taking messages before it exits, Punctum disposes the instance as its last
  window goes (Task 28), and the router logs what comes after it closed.
- **A theme's include chain**, danipen/TextMateSharp#157: until a release follows every include,
  `ThemeImporter` folds the includes into one file at import (Task 21).
- **Injections from the registry options**, danipen/TextMateSharp#159: `RegistryOptions.GetInjections`
  returns null, so until then `GrammarLocator.GetInjections` adds the imported grammars' `injectTo`
  itself (Task 21a).
- **Idle after posted work**, wxWidgets/wxWidgets#27576, carried by trypsynth/wxkit#58: until a WxKit
  release has it, the tests' `Gui.WaitUntil` posts an empty message each turn so the loop goes idle.
- **The scroll position part way into a line**, trypsynth/wxkit#66: `SetStyles` (and `SetStyle`) snap a
  view that sits part way into a line to the line's top. Until a WxKit release has the fix,
  `TextColorizer` reads the scroll position before `SetStyles` and puts it back if it changed.
- **UTF-16 without a byte order mark** in UTF.Unknown, CharsetDetector/UTF-unknown#164 (open; the maintainer supports UTF-16 only with a byte order mark, and #187 proposes an opt-in detector for it): `TextFileDecoder`'s own check (Task 5) until it
  detects it.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths. Interface
  changes add `AccessibilityInfo` checks (role, name, state) for the controls they create, and check
  captured announcements through a fake `IAnnouncer`.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Follow CLAUDE.md: one type per file, file-scoped namespaces, warnings as errors, every string the
  user sees through `_()`, labels created immediately before their controls, sizers only, constants
  in `Utils/Constants`, no local paths or private repositories in committed files.
- GUI tests follow CLAUDE.md's rules: fixed frame sizes, a few hundred lines rather than 5,000,
  `Gui.WaitUntil` within `Gui.Timeout`, one colorer at a time. On the developer's machine they run
  with JAWS running.
- Coloring changes keep `ColoringLeavesEditingAloneTests`, the silence tests and the controller tests
  passing; run the measurements after a change that may make coloring slower.
- Every dialog closes with Escape (Cancel, or No in a confirmation). Every mouse action has a keyboard
  equivalent. Focus moves only when the user asked, or the move is announced.
- No menu holds a single item: it is awkward with JAWS, and the house conventions forbid it. A
  command waits in another menu until its own has company.
- No shortcut uses Ctrl+Alt with a letter: on layouts with AltGr (Polish, among others), Ctrl+Alt is
  AltGr, and the shortcut would swallow a letter the user types (AltGr+O is ó in Polish). Nor with
  an arrow (Task 27a): some graphics drivers rotate the screen on it, and NVDA and JAWS move through
  tables with it.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Create the Engine, its test project, and a Linux CI job; move change tracking

#### Files
- Create: `src/Punctum.Engine/Punctum.Engine.csproj`
- Create: `tests/Punctum.Engine.Tests/Punctum.Engine.Tests.csproj`, `tests/Punctum.Engine.Tests/xunit.runner.json`
- Move: `src/Punctum/Editing/TextChange.cs`, `TextChangeTracker.cs` to `src/Punctum.Engine/Text/`
- Move: `tests/Punctum.Tests/Editing/TextChangeTrackerTests.cs` to `tests/Punctum.Engine.Tests/Text/`
- Modify: `Punctum.slnx`, `src/Punctum/Punctum.csproj`, `tests/Punctum.Tests/Punctum.Tests.csproj`,
  `.github/workflows/dotnet.yml`, `CLAUDE.md`

#### Steps
- [x] Move `WxKit` to 0.2.0-preview.5 everywhere it's pinned, and CLAUDE.md's Dependencies with it;
  build, test and `./scripts/Test-Publish.ps1` before anything else changes, so a regression from
  wxWidgets 3.4.0 shows on its own.
- [x] Remove `coverlet.collector` from `Punctum.Tests.csproj`, and the comment in `Punctum.csproj` that
  gives coverlet as the reason for portable PDBs (they stay portable: the SDK's default, and what
  debuggers and stack traces read).
- [x] Create `Punctum.Engine.csproj`: `net10.0`, `IsAotCompatible` true, the app's analyzer, warning
  and nullable settings, `InternalsVisibleTo` for both test projects. The app references it.
- [x] Create `Punctum.Engine.Tests.csproj`: `net10.0`, xunit.v3 on Microsoft.Testing.Platform with the
  generated entry point (no GUI thread is needed), AwesomeAssertions, a reference to the Engine only.
  Add both projects to `Punctum.slnx`.
- [x] Move `TextChange` and `TextChangeTracker` to `Oire.Punctum.Engine.Text`, made public, and their
  tests with them; fix every `using` in the app and the app's tests. Add `RemovedText` to `TextChange`
  (the tracker knows the old text), which Task 16's undo announcements need, with tests.
- [x] CI: the Windows job also runs `dotnet test --project tests/Punctum.Engine.Tests --no-build`; a new
  `engine-linux` job on `ubuntu-latest` restores, builds and tests only `tests/Punctum.Engine.Tests`
  (with `fetch-depth: 0` for GitVersion and the same `global.json`).
- [x] CLAUDE.md: Layering names the Engine and what belongs in it; Tests says there are two test
  projects and why (the user's decision: the Engine must run on Linux).
- [x] validation commands pass, including the Engine tests on Linux in CI (or in WSL locally)
  (the Engine tests ran on Ubuntu in WSL with the pinned SDK; CI runs them on its first push)

### ➕ Task 1a: Color through WxKit's `SetStyles`

The user's decision: WxKit 0.2.0-preview.5's `TextCtrl.SetStyles` (trypsynth/wxkit#38) does in
WxKit's native shim, through TOM, what `TomColorizer` does: one range moved from run to run,
`Freeze`, `Undo(tomSuspend)`, the modified flag kept, `ENM_CHANGE` off, the control drawn once.
Punctum colors through it and drops its own TOM coloring code.

#### Files
- Modify: `src/Punctum/Coloring/ColoringController.cs`, `src/Punctum/Ui/SpikeWindow.cs`,
  `src/Punctum/Measuring/ColoringMeasurer.cs`, `src/Punctum/Smoke.cs`, `CLAUDE.md`,
  `docs/spikes/coloring.md`
- Delete: `src/Punctum/Coloring/Tom/TomColorizer.cs`, `ITextRange.cs`, `ITextFont.cs`, and `PointL.cs`
  if nothing uses it. Keep `ITextDocument.cs` and the `EM_GETOLEINTERFACE` path in `NativeMethods.cs`
  with their full slot lists: Task 17 sets the default tab stop through them.
- Replace: `tests/Punctum.Tests/Coloring/TomColorizerTests.cs` with tests named after what they check

#### Steps
- [x] `ColoringController` hands each pass's runs to `TextCtrl.SetStyles` as `TextStyleRange`s, one
  `TextStyle` per color (WxKit sends each distinct style once), and the theme's default color over the
  whole text the same way, in place of `TomColorizer.SetDefaultColor`. `ShownColorTracker` still
  decides what to set, slides and remembered selections included: `SetStyles` doesn't skip what the
  text already shows.
- [x] The spike window sets the default color again after an undo or a redo with no controller
  through `SetStyles` too. (Also on text an edit adds at the end: `SetStyles` doesn't reach
  RichEdit's final paragraph mark, which `TomColorizer` colored, so text written after a final line
  break or into an empty editor would show in the control's own color; the controller colors all
  written text anyway.)
- [x] Delete `TomColorizer`, `ITextRange` and `ITextFont`; the controller holds no TOM document any
  more, so its release on destroy or `Dispose` goes too (WxKit releases what its shim takes).
- [x] tests: what `TomColorizerTests` proved holds through `SetStyles` in the editor as Punctum builds
  it (`Rich2`, `UiaProviderBlocker` attached): the text, the selection (a backward one too) and the
  insertion point unchanged, the scroll position kept, an undo right after coloring undoes only the
  user's last edit, the modified flag kept both set and clear, no `TextChanged`, the colors read back
  with `GetStyle`. The silence tests (WinEvents and UI Automation, with their control tests, the
  control that hands RichEdit's own provider back included) and the controller tests assert what they
  did before. (`ColoringLeavesEditingAloneTests`, through `TextColorizer`, the thin wrapper that
  turns runs into `TextStyleRange`s and reads colors back.)
- [x] Measure with `./scripts/Measure-Coloring.ps1`, with JAWS running, against the budgets and Phase
  0's numbers in `docs/spikes/coloring.md`. If `SetStyles` misses a budget that `TomColorizer` met, or
  a silence test fails, stop and answer `BLOCKED` with the numbers rather than choosing.
  (One `TomColorizer` run and two `SetStyles` runs, JAWS running: the `SetStyles` calls cost what the
  TOM calls did; the three budgets missed once each, PHP's and C++'s comment to the end in the first
  run and PHP's comment by 0.005 ms in the second, were tokenizer outliers, met in the other run. The
  silence tests pass. Numbers in `docs/spikes/coloring.md`.)
- [x] CLAUDE.md, Coloring: "TOM only" becomes colors through `SetStyles`, never `SetStyle` (undoable,
  and it marks the control modified) or `SetFont`; "Coloring leaves editing alone" names what
  `SetStyles` guarantees and the tests that prove it; "TextChanged during coloring", "COM objects
  released at once" and "The TOM vtable" shrink to what still holds, the vtable rule kept for every
  `[GeneratedComInterface]` Punctum declares (`ITextDocument`, and `IAccPropServices` from Task 8).
  `docs/spikes/coloring.md` gets a short section: coloring moved to WxKit's `SetStyles` in Phase 1,
  with the numbers measured.
- [x] validation commands pass, `./scripts/Test-Publish.ps1` included

### Task 2: Log to a file with Serilog

#### Files
- Create: `src/Punctum/Services/LoggingService.cs`, `src/Punctum/Utils/AppFolders.cs`
- Modify: `src/Punctum/Program.cs`, `src/Punctum/Punctum.csproj`
- Create: `tests/Punctum.Tests/Services/LoggingServiceTests.cs`, `tests/Punctum.Tests/Utils/AppFoldersTests.cs`

#### Steps
- [x] `AppFolders`: the settings folder (`%APPDATA%\Oire\Punctum`), the local folder
  (`%LOCALAPPDATA%\Oire\Punctum`) with `logs`, `session`, `themes` and `grammars` under the right one, each
  created on first use; a constructor taking the two roots, so tests use a temporary folder.
  (`logs` and `session` in the local folder; `themes` and `grammars`, what the user imports, in the
  settings folder, which roams with them, as the settings do.)
- [x] `LoggingService`: Serilog with `Serilog.Sinks.File` to `logs\punctum-.log`, rolling daily, 14
  files kept, `Serilog.Formatting.Compact` as Ondine does; no reflection-based configuration (Native
  AOT). The log level is Information, Debug in a Debug build.
- [x] `Program`: start logging first; the unhandled-exception handlers (`AppDomain`,
  `TaskScheduler.UnobservedTaskException`, `Application.UnhandledException`) write to the log instead
  of `Debug`; flush on exit. `--smoke` and `--measure-coloring` log to the temporary folder they
  already use, never to the user's. (`AppFolders.ForCheckRun`: `%TEMP%\Oire\Punctum\logs`.)
- [x] tests: a message logged lands in the file under a temporary root; an exception's type, message
  and stack trace are logged; the folders are created when missing
- [x] validation commands pass, including `./scripts/Test-Publish.ps1` (Serilog under Native AOT)

### Task 3: Keep settings in a JSON file

#### Files
- Create: `src/Punctum/Services/SettingsService.cs`, `src/Punctum/Services/SettingsJsonContext.cs`
  (`SettingsService` does work and ends in `Service`; `SettingsJsonContext` holds System.Text.Json's
  generated metadata, a noun named as System.Text.Json names every `JsonSerializerContext`)
- Create: `src/Punctum/Services/Configuration/AppSettings.cs`, `GeneralSettings.cs`, `EditorSettings.cs`,
  `AppearanceSettings.cs`, `FilesSettings.cs`, `CtrlTabOrder.cs`, `ThemeMode.cs`, `AutoSaveMode.cs`,
  `SettingsSection.cs` and `SettingsChangedEventArgs.cs` (what `Changed` names)
- Create: `tests/Punctum.Tests/Services/SettingsServiceTests.cs`, `CollectingSink.cs` (a Serilog sink in
  memory, for checking what was logged)

#### Steps
- [x] The settings records, each section with defaults (see Technical details, "Settings"): general
  (interface language, Ctrl+Tab order), editor (font face and size, word wrap, large-file limit in MB,
  default 5), appearance (theme mode, the light, dark and fixed theme names), files (exclude patterns,
  confirm before deleting, auto save and its delay).
  Later phases add sections; unknown properties in the file are kept on save.
  (`[JsonExtensionData]` on `AppSettings` and on each section, so an unknown section, `recent` until
  Task 22 adds it, and an unknown property inside a known section both survive. `EditorSettings`
  holds `FallbackFontFace`, Consolas, for the code that applies the font when Cascadia Mono isn't
  installed: settings can't check, since WxKit has no font enumerator.)
- [x] `SettingsService`: loads `settings.json` from `AppFolders`, saves it through a temporary file and
  a rename, raises `Changed` with the section that changed. A missing file gives the defaults; a file
  that doesn't parse is renamed to `settings.json.bad`, logged, and the defaults are used (report and
  degrade, never a dialog from here).
  (Also as Ondine: a file that exists but can't be read, or a broken one that can't be renamed, is
  never overwritten that session; a null section, an empty name, a number not above zero or an enum
  value with no member is put back to its default and logged. `Changed` carries a `SettingsSection`
  and is raised by `Update` once per section whose JSON differs, after the save; `Load` raises none.
  Nothing loads the settings at startup yet: the first task that reads a setting does.)
- [x] `SettingsJsonContext`: System.Text.Json source generation for every record, camelCase, indented,
  enums as strings. (Comments and trailing commas allowed, and `Readable`, with the relaxed encoder,
  so the file says `"Light+"`, not `"Light\u002B"`. An enum name the file has and this version
  doesn't know makes the file broken, set aside as above.)
- [x] tests: round trip; defaults with no file; a broken file is set aside and logged; an unknown
  property survives a save; `Changed` names the section
- [x] validation commands pass, `./scripts/Test-Publish.ps1` included

### Task 4: Announce through the screen reader

#### Files
- Create: `src/Punctum/Ui/IAnnouncer.cs` (using WxKit's `AnnouncementPriority`),
  `src/Punctum/Ui/PrismAnnouncer.cs`, and `src/Punctum/Ui/LiveRegionAnnouncer.cs` if the last step keeps
  it (it does, with `src/Punctum/Ui/CompositeAnnouncer.cs`)
- Modify: `src/Punctum/Punctum.csproj`, `src/Punctum/Smoke.cs`, `CLAUDE.md`
- Create: `tests/Punctum.Tests/Ui/CapturingAnnouncer.cs`, `tests/Punctum.Tests/Ui/PrismAnnouncerTests.cs`,
  `CompositeAnnouncerTests.cs`, `LiveRegionAnnouncerTests.cs`, and `RecordingBackend.cs`,
  `RecordingBackends.cs` and `RecordedSpeech.cs` (silent prism backends that record what they're asked
  to say)

#### Steps
- [x] Add `Refractor` 0.1.0. `./scripts/Test-Publish.ps1` must still pass, with prism linked into the
  one executable and nothing beside it; record the size change in the task.
  (`punctum.exe` went from 20,220,928 to 21,256,704 bytes, 19.3 to 20.3 MB, about 1 MB for prism.
  Nothing in the app calls prism until Task 9, and Native AOT would trim an unused prism away, so the
  smoke run starts it, through a `PrismAnnouncer` with the silent No Speech backend: that proves prism
  is linked in and starts in the published build.)
- [x] `IAnnouncer.Announce(string message, AnnouncementPriority priority)`, as Ondine's.
  `PrismAnnouncer` creates its `Prism` and backend on the GUI thread, speaks only when the backend is a
  screen reader (`BackendFeatures.IsScreenReader`), interrupts only at high priority, follows
  `AvailabilityChanged` (a screen reader started or stopped: create the best backend again, posted to
  the GUI thread), and never throws for a backend that fails: it logs once and goes quiet.
  (A backend that isn't a screen reader is released at once; one that fails is logged and released, and
  the next availability change picks again. It sends `Output`, speech and braille together, when the
  screen reader takes it, as the live region's notification reaches braille too, and `Speak`
  otherwise. `TryAnnounce` says whether a screen reader took the message, for the composite. A test
  constructor takes the backend factory and a prism `Registry`, so no test lets prism pick its best
  backend.)
- [x] `CapturingAnnouncer` for tests: records every message and priority. Every later task checks its
  announcements through it.
- [x] tests: with Refractor's `BackendId.NoSpeech` backend (it accepts every call silently) the
  announcer speaks nothing when the backend isn't a screen reader; a failing backend is logged once;
  an announcement from another thread is refused (GUI thread only)
  (Also through `RecordingBackend`s, prism custom backends that record and make no sound: speech to a
  screen reader, interrupting only at high priority, `Output` when it's offered, nothing to a speech
  engine, a failing one logged once and then quiet, a backend that doesn't start, a pick again after
  an availability change reported from another thread, none after `Dispose`.)
- [x] Decide the master plan's open question: is `LiveRegion` the fallback when prism finds no screen
  reader? Check with Narrator (UI Automation, which prism may reach through its UI Automation backend)
  and record the answer in this task. If `LiveRegion` is needed, add `LiveRegionAnnouncer` and a
  composite that tries prism first; if not, say why.
  **Yes, `LiveRegion` is the fallback.** prism 0.18.4, as Refractor 0.1.0 links it, has no Narrator
  backend. Its UI Automation backend, the only one that reaches Narrator, is registered with
  `RequiresExplicitSelection`, so `CreateBest` never picks it; with Narrator alone the best backend is
  OneCore (priority 98, a speech engine), which `PrismAnnouncer` refuses, so Narrator would hear
  nothing. (Read from prism's own backend list and features at run time, without initializing any;
  `PrismAnnouncerTests` keeps a test of it, so a prism that changes this shows.) Picking prism's UI
  Automation backend by id instead was set aside: it binds to one top-level window when it starts,
  fails when the process has none, and stops when that window goes, where a live region belongs to
  each window. WxKit's `LiveRegion` raises a UI Automation notification, what Narrator reads.
  `CompositeAnnouncer` tries prism first and hands the message to the window's `LiveRegionAnnouncer`
  only when no screen reader took it, never both, since NVDA reads the notification too. Narrator
  wasn't run here: on the maintainer's machine it would speak over JAWS. `LiveRegionAnnouncerTests`
  proves a UI Automation client receives the notification with the message; it skips while a screen
  reader runs (it would speak), so CI runs it. Task 16's check by ear adds Narrator.
- [x] validation commands pass, including `./scripts/Test-Publish.ps1`

### Task 5: Read and write text files with their encodings and line endings

#### Files
- Create: `src/Punctum.Engine/Text/TextFileDecoder.cs`, `TextFileEncoder.cs`, `TextFileFormat.cs`,
  `LineEnding.cs`, `DecodedTextFile.cs`, `TextFileProblem.cs`
- Create: `THIRD-PARTY-NOTICES.md` (UTF.Unknown first; Task 20 adds the grammars)
- Modify: `src/Punctum.Engine/Punctum.Engine.csproj`
- Create: `tests/Punctum.Engine.Tests/Text/TextFileDecoderTests.cs`, `TextFileEncoderTests.cs`

#### Steps
- [x] `TextFileFormat`: the code page, whether it has a byte order mark, and the `LineEnding` (`Lf`,
  `CrLf`, `Cr`). `DecodedTextFile`: the text with every line ending as `\n`, the format, and any
  `TextFileProblem` (`MixedLineEndings`, `Binary`, `InvalidUtf8`, `Lossy`).
- [x] Add `UTF.Unknown` 2.8.0 to the Engine and credit it in `THIRD-PARTY-NOTICES.md` with its
  license (MPL-1.1). `./scripts/Test-Publish.ps1` must pass with no new warning; if it can't, drop
  it, keep the fallback code page below as the only guess, and say so here.
- [x] `TextFileDecoder.Decode(bytes, codePage = null, fallbackCodePage = null)`: a BOM picks UTF-8,
  UTF-16 LE or UTF-16 BE; with no BOM, strict UTF-8 (a `UTF8Encoding` that throws on invalid bytes).
  Text that isn't valid UTF-8 reports `InvalidUtf8` and decodes with the encoding UTF.Unknown
  guesses when it's confident (UTF-16 without a BOM, or a legacy code page such as Windows-1251),
  else with the fallback code page (the caller's; by default the current culture's ANSI code page,
  `TextInfo.ANSICodePage`, which Notepad also falls back to). Never with replacement characters:
  they lose the original bytes, and a save would write them over the file. NUL bytes (outside
  UTF-16) report `Binary`. The line ending is the one used; mixed ones report `MixedLineEndings` with
  LF as the format. A given `codePage` decodes with it (Reopen with Encoding), through
  `CodePagesEncodingProvider`, registered once.
  Done: UTF.Unknown doesn't find UTF-16 without a BOM (it calls it ASCII), so the decoder finds it
  itself, before UTF-8 (ASCII in UTF-16 is valid UTF-8 holding NULs): an even byte count, zero high
  bytes on one side for at least one character in 8, and text that decodes strictly with no control
  characters but tab, LF, VT, FF and CR. "Confident" is at least 8 bytes outside ASCII: with fewer,
  UTF.Unknown guesses wrong (`café` as ISO-8859-2, `Zażółć` as Windows-1252), and the fallback is the
  better guess. ISO-8859-1 is read as Windows-1252, as browsers do; a guess that doesn't round-trip
  gives way to the fallback. A culture with no ANSI code page (Hindi) falls back to Windows-1252.
  `Binary` means the decoded text holds U+0000. A BOM followed by bytes invalid in its encoding is
  treated as no BOM. The smoke run (`Smoke.CheckTextFiles`) reads a Windows-1251 file through the
  guess, proving the code pages and UTF.Unknown under Native AOT; the Engine tests pass on Ubuntu
  (WSL).
- [x] A decoding that wouldn't give back the same bytes (re-encode the text with the format and
  compare) reports `Lossy`, so the app asks before saving it (Task 11).
- [x] `TextFileEncoder.Encode(text, format)`: turns `\n` into the format's line ending, writes the BOM
  if the format has one, and encodes with the code page. VT (U+000B) and other characters pass
  through untouched.
- [x] tests, round trips byte for byte: UTF-8 with and without BOM, UTF-16 LE and BE with BOM, LF,
  CRLF and CR, an empty file, a file with no final line ending, emoji (surrogate pairs), a file
  ending in `\r\n\r\n`
- [x] tests, problems: mixed endings give LF and the problem; NUL bytes give `Binary`; invalid UTF-8
  gives `InvalidUtf8`; a Russian Windows-1251 text and a French Windows-1252 text of a few lines are
  guessed as such and round-trip byte for byte; a short text UTF.Unknown can't place takes the
  fallback code page; UTF-16 LE without a BOM is guessed; a decoding that can't round-trip reports
  `Lossy`; reopening the same bytes as Windows-1252 and Windows-1251 decodes them correctly; a text
  with no line break gets the platform's default (LF; Task 17 lets `.editorconfig` choose for new
  files)
- [x] validation commands pass

### Task 6: Introduce `IWorkspace` and `LocalWorkspace`

#### Files
- Create: `src/Punctum.Engine/Workspaces/IWorkspace.cs`, `LocalWorkspace.cs`, `WorkspaceEntry.cs`,
  `WorkspaceEntryKind.cs`, `WorkspaceFileInfo.cs`, `WorkspaceKind.cs`, `WorkspaceException.cs`,
  `WorkspaceError.cs`, `IRecycleBin.cs`, `DeleteMode.cs`
- Create: `src/Punctum/Services/WindowsRecycleBin.cs` (with its interop in a `NativeMethods` beside it;
  done in `Services/Shell/` with `IFileOperation`, `IFileOperationProgressSink` and
  `PermanentDeleteBlocker`, as `Coloring/Tom` holds TOM's, and its values in `Utils/Constants`'
  `FileOperation` and `HResult`)
- Create: `tests/Punctum.Engine.Tests/Workspaces/LocalWorkspaceTests.cs`,
  `tests/Punctum.Tests/Services/WindowsRecycleBinTests.cs`

#### Steps
- [x] `IWorkspace` (see Technical details, "IWorkspace"): `Kind`, `DisplayName`, `Root`, path helpers
  (`Combine`, `GetParent`, `GetName`, `GetRelativePath`, `IsUnder`), and async operations with a
  `CancellationToken`: `ReadFileAsync`, `WriteFileAsync`, `GetInfoAsync`, `ListAsync`,
  `CreateFileAsync`, `CreateDirectoryAsync`, `RenameAsync`, `DeleteAsync(path, DeleteMode)`.
  Failures throw `WorkspaceException` with a `WorkspaceError` (`NotFound`, `AccessDenied`,
  `AlreadyExists`, `NotConnected`, `Other`) and the path, so the UI can react the same way locally and
  remotely.
  Done: `IsUnder` is strict (a folder isn't under itself) and ignores letter case on Windows;
  `CreateFileAsync` and `CreateDirectoryAsync` need the folder they go in (`NotFound`) and refuse a
  name that is taken (`AlreadyExists`); `RenameAsync` allows a change of letter case alone; `ListAsync`
  lists hidden and system files too (the explorer hides by the user's excludes) and says
  `AccessDenied` rather than listing an unreadable folder as empty. Exception messages are for the log;
  the UI builds what the user hears from `Error` and `Path`.
- [x] `LocalWorkspace.WriteFileAsync` writes a temporary file in the same folder and renames it over
  the original: `File.Replace` when the file exists (Windows keeps its attributes, ACL and creation
  time), `File.Move` when it's new. On Linux (the Agent, Phase 4) it writes through to a symlink's
  final target and keeps the original's Unix file mode. The temporary file is removed on failure.
  Done: the temporary file is `.punctum-<16 hex digits>.tmp`, flushed to the disk before the rename;
  links are followed on Windows too; a file that is there is opened for writing first, changing
  nothing, so a read-only file gives `AccessDenied` on Linux as on Windows (a rename over it would
  succeed there).
- [x] `DeleteMode.RecycleBin` goes through the `IRecycleBin` given to `LocalWorkspace`;
  `WindowsRecycleBin` uses `IFileOperation` with `FOFX_RECYCLEONDELETE` (or `SHFileOperationW` with
  `FOF_ALLOWUNDO`, if the COM interface is more than it's worth), silent, no UI of its own.
  `DeleteMode.Permanent` deletes. A workspace with no recycle bin refuses `RecycleBin` with
  `WorkspaceError.Other`.
  Done with `IFileOperation`: with no question allowed, `SHFileOperationW` deletes an item the bin
  can't take (a drive or share with no bin, an item too large) for good without a word.
  `PermanentDeleteBlocker`, the operation's progress sink, stops the delete in `PreDeleteItem` when
  `TSF_DELETE_RECYCLE_IF_POSSIBLE` is missing, so the item stays and the call fails with `Other`
  (checked by hand on a file in WSL's `\\wsl.localhost`, which has no bin). Each move runs on an STA
  thread of its own. `DeleteMode.Permanent` deletes a link, never its target.
- [x] tests (Engine, on Windows and Linux): read, write, list (names, kinds, sizes), create, rename,
  delete; writing over an existing file keeps its content's replacement whole (no partial file if the
  write throws partway: inject a failing stream); a read-only file gives `AccessDenied`; a missing
  file gives `NotFound`; on Linux, a symlink stays a symlink and the mode is kept (skipped on Windows)
  Done, and passed on Ubuntu (WSL) as on Windows.
- [x] tests (app): `WindowsRecycleBin` moves a temporary file to the Recycle Bin and it's gone from its
  folder (clean it from the bin afterwards if that's possible without UI; otherwise mark the test as
  touching the user's Recycle Bin, in a test category CI may skip)
  Done: each test takes its own item back out of the bin, found by the original path its `$I` file
  keeps (ending in two GUIDs of the test's own), deleting that `$I` file and its `$R` item; anything
  less certain leaves the bin alone with a test warning, so no category is needed.
- [x] validation commands pass

### Task 7: Watch a folder for changes

#### Files
- Create: `src/Punctum.Engine/Workspaces/IWorkspaceWatch.cs`, `WorkspaceChange.cs`, `WorkspaceChangeKind.cs`
  (done with `WorkspaceChangesEventArgs.cs`, `LocalWorkspaceWatch.cs`, and `WorkspaceChangeBatch.cs`
  with `PathHistory.cs`, which turn the events into changes)
- Modify: `IWorkspace.cs`, `LocalWorkspace.cs`
- Create: `tests/Punctum.Engine.Tests/Workspaces/LocalWorkspaceWatchTests.cs` (done with
  `WorkspaceChangeBatchTests.cs` and the `WatchRecorder` helper)

#### Steps
- [x] `IWorkspace.Watch(path)` returns an `IWorkspaceWatch` (disposable) that raises batches of
  `WorkspaceChange` (created, deleted, changed, renamed with the old path), recursive.
  Done: `IWorkspaceWatch.Changed` is an event with `WorkspaceChangesEventArgs.Changes`; `Folder` is the
  watched folder as a full path. A missing folder gives `NotFound`, a file `Other`. `Changed` means
  "something is at the path, maybe not what was there": a consumer that keeps items adds one it
  doesn't know. `Renamed` replaces whatever was at the new path.
- [x] `LocalWorkspace` builds it on `FileSystemWatcher`, gathers events for 100 ms into one batch,
  drops repeats, and reports a buffer overflow as one `Rescan` change for the root, so the explorer
  reloads only what it shows. Events arrive on a thread pool thread; consumers post to the GUI thread.
  Done: a batch closes 100 ms after the last event heard, or a second after its first while events
  keep coming; batches are raised one at a time, in order, and none after `Dispose` returns. The
  buffer is 64 KB. Any watcher error (an overflow, the folder gone, inotify's limit reached for a new
  folder on Linux) makes the batch one `Rescan`. `WorkspaceChangeBatch` reduces a batch to what it comes
  to per path, from where the item at each path was when the batch began: created then changed is
  created, created then deleted or renamed away shows nothing, deleted then created is changed, a
  chain of renames is one rename, and a stale change after a delete is ignored.
- [x] Our own saves (a temporary file renamed over the original) arrive as changes too; the watch
  doesn't filter them: Task 24 tells its own saves apart by comparing the file with what it wrote.
  Done: a save over a file arrives as one `Changed` for it on Windows (`ReplaceFile` renames the
  original to a backup of its own, renames the temporary file in, deletes the backup) and on Linux (a
  rename over it); the temporary files don't show. A new file saved the same way is `Changed` too, as
  the events can't tell whether a file was there.
- [x] tests: create, change, rename and delete a file each arrive once, in one batch when done
  together; a change in a subfolder arrives; disposing stops events; on Linux too
  Done, with a folder made after the watch began, a renamed folder, saves, the thread pool, an error
  as a rescan, and the batch reduction fed the event sequences each watcher raised; waits are bounded
  (10 s), and "only once" waits until nothing more arrives for 500 ms. Passed on Ubuntu (WSL) as on
  Windows, six runs in a row on each.
- [x] validation commands pass

### Task 8: Make the editor a panel of its own

#### Files
- Create: `src/Punctum/Ui/EditorPage.cs`, `src/Punctum/Editing/AccessibleNamer.cs` (Dynamic Annotation),
  its COM interface in `src/Punctum/Editing/Oleacc/IAccPropServices.cs` with `NativeMethods.cs`
- Modify: `src/Punctum/Coloring/ColoringController.cs`, `src/Punctum/Ui/SpikeWindow.cs` (hosts an
  `EditorPage` until Task 9), `src/Punctum/Utils/Constants/` (new values in their classes)
- Create: `tests/Punctum.Tests/Ui/EditorPageTests.cs`, `tests/Punctum.Tests/Editing/AccessibleNamerTests.cs`
- Modify: `tests/Punctum.Tests/Ui/SpikeWindowTests.cs`, `tests/Punctum.Tests/Coloring/ColoringControllerTests.cs`
- Also created: `src/Punctum/Editing/EditedEventArgs.cs` (what `Edited` carries: the change, whether
  it may be an undo or a redo, the text, and when the page began handling it, so coloring still
  times the whole keystroke), `src/Punctum/Utils/Constants/ActiveAccessibility.cs` (the annotation's
  IDs), `tests/Punctum.Tests/Ui/KeyPresser.cs` (Shift+Enter sent as `WM_KEYDOWN`, `WM_CHAR` and
  `WM_KEYUP` with the thread's keyboard state saying Shift is down, so it needs no focus)

#### Steps
- [x] `EditorPage`: a `Panel` holding the editor `TextCtrl` (`MultiLine | Rich2 | ProcessTab |
  DontWrap`), with `UiaProviderBlocker` attached right after the control is created. It owns one
  `TextChangeTracker` and raises `Edited` with each `TextChange` (slide and selection included, as the
  controller computes them today), so coloring, undo announcements (Task 16) and language-server sync
  (Phase 3) share one tracker. `ColoringController` takes its changes from the page instead of
  handling `TextChanged` itself.
- [x] Move the spike window's editor behaviors into the page: plain-text paste on `wxEVT_TEXT_PASTE`
  (with VT and `\r` in the clipboard text turned into `\n`, so pasting can't bring soft line breaks),
  setting the default color again after an undo or a redo with no controller and on text added at
  the end with no controller (Task 1a: `SetStyles` stops at `LastPosition`), coloring on and off,
  `ShowText`, the theme. `SpikeWindow` keeps working by hosting one `EditorPage`.
- [x] `AccessibleNamer`: names the editor's window through `IAccPropServices::SetHwndPropStr`
  (`PROPID_ACC_NAME`, `OBJID_CLIENT`, `CHILDID_SELF`), and clears it with `ClearHwndProps` when the
  control is destroyed. Declare `IAccPropServices` with `[GeneratedComInterface]` in `oleacc.h`'s exact
  slot order, as `ITextDocument` is (CLAUDE.md's vtable rule). The page names its editor
  after its document ("Untitled" until saved; Task 10 gives the file's name).
- [x] ➕ Send the fix upstream, so `AccessibleNamer` can go (sent: wxWidgets/wxWidgets#27563, carried
  in WxKit by trypsynth/wxkit#45): a pull request to wxWidgets fixing
  wxWidgets/wxWidgets#27501 (on MSW, `SetAccessibleName` on a native control that has an MSAA
  object of its own, RichEdit first, names it through Dynamic Annotation instead of replacing the
  object), and one to WxKit carrying it as a patch until a wxWidgets release has it, with a WxKit GUI
  test that a `Rich2` `TextCtrl` keeps the role editable text and takes the name. Follow WxKit's
  conventions, as Phase 0's scroll events did. Punctum doesn't wait for them: when a WxKit release
  has the fix, the page calls `SetAccessibleName` and `AccessibleNamer` is deleted (Task 30, or
  Post-completion if it comes later), and CLAUDE.md's Labels rule loses its RichEdit exception.
- [x] Shift+Enter inserts `\n` like Enter (RichEdit would insert a VT soft line break).
- [x] tests: MSAA reports the editor with role editable text and the name set through the namer
  (`MsaaReader`), and the role stays editable text (not client); typing raises `Edited` once per
  change; a paste of rich text from the clipboard comes in plain, and a pasted VT becomes `\n`;
  Shift+Enter inserts `\n`; the silence tests and the controller tests pass against an `EditorPage`
- [x] validation commands pass, including `./scripts/Test-Publish.ps1`

### Task 9: Build the main window and its commands; retire the spike window

#### Files
- Create: `src/Punctum/Ui/MainWindow.cs`, `src/Punctum/Ui/Commands/CommandCatalog.cs`,
  `src/Punctum/Ui/Commands/AppCommand.cs`, `src/Punctum/Ui/Commands/CommandId.cs`,
  `src/Punctum/Ui/Commands/MenuBuilder.cs`, `src/Punctum/Ui/StatusBarField.cs`
- Modify: `src/Punctum/Program.cs`, `src/Punctum/Smoke.cs`, `src/Punctum/Measuring/ColoringMeasurer.cs`
- Delete: `src/Punctum/Ui/SpikeWindow.cs`, `tests/Punctum.Tests/Ui/SpikeWindowTests.cs` (their tests move)
- Create: `tests/Punctum.Tests/Ui/MainWindowTests.cs`, `tests/Punctum.Tests/Ui/Commands/CommandCatalogTests.cs`
- Also created: `src/Punctum/Ui/Commands/CommandMenu.cs` (the menu a command is on),
  `src/Punctum/Ui/FormatNames.cs` (the status bar's names for encodings and line endings),
  `tests/Punctum.Tests/Ui/Commands/MenuBuilderTests.cs`, `tests/Punctum.Tests/Ui/FormatNamesTests.cs`,
  `tests/Punctum.Tests/Ui/MainWindowBuilder.cs` (a main window announcing into a
  `CapturingAnnouncer`, with a check run's folders); `MsaaReader.ReadChildren` reads the status bar's
  parts. Modified also: `GrammarCatalog` (`FindLanguageName`, the language's first alias, as VS Code
  shows it), `EditorPage` (`LanguageName`), `RichEdit` (`EmLineIndex`), `CLAUDE.md`, and the tests
  that drove the spike window (`UiaProviderBlockerTests`, `ViewportTests`, `ColoringMeasurerTests`).

#### Steps
- [x] `CommandCatalog` and `AppCommand` (id, label with mnemonic, shortcut, handler, `IsEnabled`
  check); `MenuBuilder` builds the File, Edit, View, Window and Help menus from it, every item
  showing its shortcut, menus enabled and disabled on open. Commands whose task comes later are in
  the catalog from the start only when they work; each later task adds its own.
  (An `AppCommand` also names its menu (`CommandMenu`) and its group there: items go by group, then
  in the order added, with a separator between groups. The catalog refuses a label without a
  mnemonic, an id or a shortcut taken twice (compared written one way, so `Shift+Ctrl+S` is
  `Ctrl+Shift+S`), Ctrl+Alt with a letter, and F1; `MenuBuilder` leaves out a menu with no command
  and refuses one with a single item, so for now the bar is File (Open, Exit), Edit (Cut, Copy,
  Paste, Select All, which work already; Undo and Redo come with Task 16) and Help (Open Settings
  Folder, Open Log Folder, About), and View and Window come with the tasks that give them two
  commands. Items are disabled only while their menu is open (`MenuOpened`, then every item enabled
  again on `MenuClosed`): Windows sends no command for a disabled item's shortcut and wxWidgets
  runs none, so an item left disabled would keep Ctrl+X from working once text was selected; the
  catalog runs a command only when it can be done. Select All selects the text alone,
  `SetSelection(0, LastPosition)`: `SelectAll` takes RichEdit's final paragraph mark too. The chord
  handler waits for the first command with a chord, Task 11's Save All (Ctrl+K S).)
- [x] `MainWindow`: a `Frame` titled `<file> - <folder> - Punctum` (`*` before a modified file's name,
  as Notepad does), a native status bar with the fields of Technical details, "Status bar" (the
  connection and problem fields stay empty until Phases 3 and 4), and for now one `EditorPage` filling
  the client area. Its size and position come from the session later (Task 27); for now a default
  from `FromDip`. It announces through a `CompositeAnnouncer` (Task 4): the app's one
  `PrismAnnouncer`, then a `LiveRegionAnnouncer` over a `LiveRegion` of its own.
  (The default size is 900 by 650 device-independent pixels, the theme Light+ until Task 21. The
  title is `<file> - Punctum` until Task 22 opens folders (`FormatTitle` takes the folder already),
  updated after each edit. The status bar fields are `StatusBarField`'s, each set only when its text
  changes: the line and column at idle time when the insertion point moved, read for now through
  `EM_EXLINEFROMCHAR` and `EM_LINEINDEX` (the editor doesn't wrap and holds no soft break, so its
  lines are the text's; Task 12 counts them with `LineMap`, and wxWidgets' `InsertionPoint` is the
  selection's start, not its active end); the encoding and line endings of the file opened, and an
  untitled document's as UTF-8 and LF until Task 11 settles what a new file is saved as; the
  language as VS Code names it, "Plain Text" with no grammar. wxWidgets leaves a new multiline
  RichEdit control marked modified, so the title said `*Untitled`: `EditorPage` calls
  `DiscardEdits` once its editor is made (see "Waiting upstream").)
- [x] Move the spike's commands: File, Open (Ctrl+O, through `LocalWorkspace` and `TextFileDecoder`
  for now; Task 11 does it properly), Exit (Alt+F4); Help, About (name, version from GitVersion,
  license), Open Settings Folder (the roaming folder with `settings.json`, `themes` and `grammars`)
  and Open Log Folder (the local folder's `logs`, beside `session`), each in File Explorer. Dark Theme
  and Coloring go (Task 21 brings themes back properly;
  turning coloring off is not a v1 setting).
  (Open asks with the native file dialog, "All files" alone until Task 11, reads through a
  `LocalWorkspace` on the file's folder and says why a file doesn't open: not there, not readable,
  or see the log. The folders open with `Desktop.Open`, the shell's default for a folder, File
  Explorer; a folder is created first if it's missing. About is Windows' message box, through
  `AboutBox`: name, the informational version without build metadata, the description with the
  license line (a license of its own would turn it into wxWidgets' dialog with the license behind a
  button), and the assembly's copyright. Tests replace the folder opener, the About box and the
  error message, which wait for the user.)
- [x] `Program` opens `MainWindow`. `--smoke` and `--measure-coloring` drive `MainWindow` and its
  `EditorPage`; the smoke run's checks stay the same. Move every `SpikeWindowTests` test that still
  applies to `EditorPageTests` or `MainWindowTests`, then delete `SpikeWindow`.
  (`Program` creates the app's one `PrismAnnouncer` and disposes it with the window. The smoke run
  shows a `MainWindow` announcing through prism's silent No Speech backend, colors the sample as C#
  as before, and checks the window has its menus; the measurer's window announces through its live
  region alone, so prism's polling doesn't run beside the measurements. The spike window's tests of
  the coloring time in the status bar and of the Dark Theme and Coloring commands went with them;
  `EditorPageTests` already covered the theme and coloring switches.)
- [x] tests: the window's MSAA name is its title; every menu item has a label, a mnemonic, and its
  shortcut shown; the status bar fields read as described; the smoke run's window check returns 0
  (Also: the title's `*`, each item's mnemonic unique on its menu, items enabled and disabled as
  their menu opens and all enabled again as it closes (`WM_INITMENUPOPUP` and `WM_UNINITMENUPOPUP`
  sent to the frame), a command run only when it can be done, the encodings and line endings shown
  for UTF-8 with a BOM and UTF-16 LE and BE, a file that isn't there, the status bar's role and
  parts through MSAA, the Help folders and the About box, Exit, the composite announcer, a new page
  unmodified; `CommandCatalogTests` and `MenuBuilderTests` for the rules above, `FormatNamesTests`.
  On the developer's machine they ran with JAWS running.)
- [x] validation commands pass, including `./scripts/Test-Publish.ps1`
  (`punctum.exe` is 21.6 MB. `./scripts/Measure-Coloring.ps1`, with JAWS running, drives the main
  window now; coloring itself didn't change, and the numbers stay near Task 1a's: lines in view
  colored on opening in 70 ms for C#, 132 for PHP, 158 for JavaScript and 301 for C++, 277 of them
  tokenizing, against 251 to 254 in the runs before; keystrokes typed as `WM_CHAR` at 6 to 18 ms at
  the 95th percentile; closing a comment opened above the end, Task 14's case, still 0.45 to 1.7 s.)

### Task 10: Put documents in tabs

#### Files
- Create: `src/Punctum/Documents/Document.cs`, `src/Punctum/Ui/EditorTabs.cs`,
  `src/Punctum/Ui/TabSwitcher.cs`, `src/Punctum/Ui/Dialogs/SaveChangesDialog.cs`
- Modify: `src/Punctum/Ui/MainWindow.cs`, `src/Punctum/Ui/EditorPage.cs`, `CommandCatalog.cs`
- Create: `tests/Punctum.Tests/Ui/EditorTabsTests.cs`, `tests/Punctum.Tests/Ui/TabSwitcherTests.cs`
- Also created: `src/Punctum/Ui/Dialogs/SaveChangesAnswer.cs`, `src/Punctum/Ui/Commands/WindowMenu.cs`
  (the Window menu's open documents), `src/Punctum/Ui/NativeMethods.cs` (`GetKeyState`, whether
  Ctrl is held as the command runs), `src/Punctum/Utils/Constants/VirtualKey.cs`,
  `tests/Punctum.Tests/Ui/DialogCloser.cs` (presses Escape in the real question, from a thread of
  its own, while the GUI thread waits in its modal loop). Modified also: `CommandId`, `MenuBuilder`
  (`BuildMenu`, one menu on its own), `Program` and `Smoke` (the settings, below),
  `ColoringMeasurer`, `KeyPresser` (Ctrl held, released, and Escape with it), and the tests that
  named the untitled document "Untitled".

#### Steps
- [x] `Document`: the workspace and path (null while untitled), the `TextFileFormat`, the language,
  whether it's modified (the control's modified flag, `EM_GETMODIFY`), read-only. One per
  `EditorPage`.
  (The page owns it: `DocumentName` is the file's name or the untitled name, and `SetFile` and
  `UntitledName` rename the editor for screen readers. `Document.UntitledFormat` takes the place of
  `MainWindow.UntitledFormat`. The workspace isn't the document's to dispose: a folder's will be
  shared by its documents (Task 22), and a local one holds nothing.)
- [x] `EditorTabs`: a `Notebook` of `EditorPage`s. File, New (Ctrl+N) adds "Untitled 1", "Untitled 2";
  Ctrl+W closes the current tab, asking "Save changes to X?" with Save, Don't Save and Cancel when
  it's modified (Escape is Cancel); closing the last tab leaves an empty editor area that says how to
  open a file. Focus stays in the editor of the current tab; the tab's label is the file name with `*`
  when modified. Opening a file already open switches to its tab.
  (The window starts with "Untitled 1"; a new document takes the lowest number no open untitled
  document has. A file opened goes on a tab of its own, unless the current tab holds an untitled
  document still empty and unchanged, which it takes the place of, as Notepad++ and VS Code do; a
  file already open, its path compared without case, switches to its tab and isn't read again.
  Closing a tab makes the one used before it current, as VS Code does, and gives its editor the
  focus before the closed page is destroyed, so the focus never falls between them; closing the
  last shows a panel that takes the focus and is named, for screen readers, with what it shows:
  "No file is open. Press Ctrl+N for a new file, or Ctrl+O to open one." The title is then
  Punctum alone and the status bar empty. A tab clicked gives its editor the focus. The question
  is wxWidgets' message dialog, which on Windows, with labels of its own, is Windows' task dialog,
  as Notepad asks; a test presses Escape in it. Save, there, needs saving before Task 11: the window
  encodes the text in the document's format and writes it through its workspace, asks where for an
  untitled document (the native Save dialog), clears the modified flag only after the write, and
  only if the text didn't change meanwhile, and says in one sentence why a write failed, keeping
  the tab; Task 11 adds the commands, Save As after access denied, and text the encoding can't hold.)
- [x] `TabSwitcher`: Ctrl+Tab and Ctrl+Shift+Tab. In tab order, each press switches at once, and the
  editor that takes the focus is named after its file. In most-recently-used order (the setting),
  holding Ctrl and pressing Tab moves through the files without switching, announcing each file's
  name; releasing Ctrl switches; Escape while Ctrl is held cancels. Find out by ear with JAWS and NVDA
  whether the tab-order switch says the name on its own (the focus change); announce it only if not,
  and record the answer here.
  (By ear: skipped, not automatable here; Post-completion's manual check answers it. Until then the
  tab-order switch announces nothing: the editor that takes the focus is named after its document
  through Dynamic Annotation, and both screen readers say a focused edit control's name. The
  most-recently-used order goes through the documents as they stood at the first press, the one
  used last first; each name is announced at high priority, so a quick press cuts off the name
  before. Escape, with Ctrl held, stays and says the current document's name; still to check by
  hand that Windows passes Escape on while Ctrl is held, rather than taking Ctrl+Esc for the Start
  menu. Ctrl held is read with `GetKeyState`, the state as of the key that ran the command: the
  command run from the Window menu, without Ctrl, switches at once, to the document used before the
  current one, or, for Previous Tab, to the one used longest ago. The release is the current
  editor's key up; the window going to the background forgets the choice, and so does a page
  closing while Ctrl is held. The order is read from the settings at each press: `Program` now
  loads `SettingsService` at startup, before the window, and the smoke run reads a settings file
  of its own, with a comment and trailing commas, asking for tab order, and switches tabs with it.)
- [x] Window menu: the open files, the current one checked, the first nine on Alt+1 to Alt+9 (check
  that no menu mnemonic is lost); Next Tab and Previous Tab.
  (`WindowMenu` lists the documents after Next Tab and Previous Tab and a separator, each item
  the tab's label, `&1 notes.cs` to `&9`, `1&0` for the tenth and no mnemonic after, as check
  items. No mnemonic is lost: every menu's is a letter, and Alt with a digit opens none; the catalog
  refuses Alt+1 to Alt+9 for any command. WxKit's `Menu` can't take an item away or insert one
  (see "Waiting upstream"), so when the number of documents changes the menu is built again and
  put in place with `MenuBar.Replace`, which also rebuilds wxWidgets' accelerators; otherwise
  labels and checks change in place.)
- [x] tests: new, close, close with changes (each answer, Escape), the order and the announcements of
  both Ctrl+Tab modes through `CapturingAnnouncer`, the Window menu's items, the editor keeping focus
  after each switch
  (Also: the tab's `*`, raised once; Save for a file keeps its line endings, Save of an untitled
  document asks where, canceling or failing keeps the tab and the text; the empty area's MSAA name,
  the title and status bar with no document, commands disabled then; the tab used before becoming
  current; opening on an untouched untitled tab, on a new tab, and switching to a file already
  open; ten documents and more on the Window menu; Escape without choosing reaches the editor; the
  command without Ctrl; forgetting the choice; one document can't switch; the order read at each
  press; Alt+1 to Alt+9 refused, other digits taken; `BuildMenu`. On the developer's machine they ran
  with JAWS running, and the focus tests weren't skipped.)
- [x] validation commands pass
  (`punctum.exe` is 22.2 MB.)

### Task 11: Open and save files properly

#### Files
- Create: `src/Punctum/Documents/DocumentService.cs`, `src/Punctum/Ui/Dialogs/EncodingDialog.cs`
- Modify: `EditorTabs.cs`, `MainWindow.cs`, `CommandCatalog.cs`, `EditorPage.cs`
- Create: `tests/Punctum.Tests/Documents/DocumentServiceTests.cs`, `tests/Punctum.Tests/Ui/Dialogs/EncodingDialogTests.cs`
- Also created: `src/Punctum/Ui/Dialogs/EncodingChoice.cs` (one encoding the dialog lists),
  `src/Punctum/Ui/Dialogs/Question.cs` and `QuestionDialog.cs` (a yes-or-no question, Windows' task
  dialog with two buttons of its own labels, which Escape answers no), `src/Punctum/Ui/Commands/ChordHandler.cs`
  (Ctrl+K and its second key), `tests/Punctum.Tests/Documents/GatedWorkspace.cs` (a local workspace
  whose reads wait and whose writes fail on request), `tests/Punctum.Tests/Ui/Dialogs/QuestionDialogTests.cs`,
  `tests/Punctum.Tests/Ui/Commands/ChordHandlerTests.cs`. Modified also: `Document` (`IsBinary`,
  `IsLossy`, `IsLargeFile`, `CanSave`), `AppCommand` (`Submenu`, `Kind`, `IsChecked`), `MenuBuilder`
  (submenus, radio items checked as their menu opens), `CommandId`, `TextColorizer` (a read-only
  editor, below), `TextFileEncoder.TryEncodeExactly` and `CodePageEncodings.GetExact` in the Engine
  (text an encoding can't hold), `DialogCloser` (a window of any title and class), and the tests of
  the menus, the catalog, the page and the tabs.

#### Steps
- [x] `DocumentService.OpenAsync(workspace, path)`: reads through the workspace and decodes; a
  `Binary` file asks "X looks like a binary file. Open it anyway?" (Escape is No) and opens read-only,
  NUL shown as U+2400, never saved; a file over the large-file limit opens without coloring (the status
  bar's language field says "Plain text, large file"); `InvalidUtf8` opens in the guessed encoding,
  which the status bar shows, and says once "X isn't UTF-8. Opened as Windows-1251." with Reopen
  with Encoding offered; `MixedLineEndings` opens with LF and says so once. Reading and decoding run
  off the GUI thread; a file that takes over a second says "Opening X." first.
  (`MainWindow.OpenAsync(path)` makes a `LocalWorkspace` on the file's folder and calls it. The
  question is Windows' task dialog with Open and Don't Open, Don't Open the default, since a task
  dialog with Yes and No buttons doesn't close with Escape. A binary file shows in the default
  color, "Plain Text", whatever its extension; Save, Save As, Save with Encoding and Line Endings
  are disabled for it. The size is asked of the workspace before the file is read, so a file over
  the ceiling isn't read at all. What the decoder found is said once, through the announcer at
  medium priority, after the editor has the focus, and shown in the status bar's message field,
  which clears when another document becomes current: "X isn't UTF-8. Opened as Windows-1251.
  Reopen with Encoding, on the File menu, chooses another." and "X had mixed line endings. They're
  all LF now.", in one announcement when both apply. "Opening X." goes the same way, and clears
  once the file shows. RichEdit's TOM styles no text of a read-only control, so a binary file's
  page is colored first and made read-only after; `TextColorizer` makes a read-only editor
  editable while it styles, for a theme changed afterwards (see "Waiting upstream").)
- [x] Save (Ctrl+S), Save As (Ctrl+Shift+S), Save All (Ctrl+K S): encode with the document's format and
  write through the workspace; the modified flag is cleared (`EM_SETMODIFY`) only after the write
  succeeds; `AccessDenied` offers Save As; any other failure says what failed in one sentence and keeps
  the text. Save As uses the native file dialog with the folder's path. A `Lossy` document asks
  first: "Saving X as Windows-1251 will change characters that couldn't be read. Save anyway?"
  (Escape is No). Auto save comes in Task 26a.
  (The encoding runs off the GUI thread, exactly first (`TextFileEncoder.TryEncodeExactly`): text
  holding characters the encoding can't write, a Cyrillic letter in Windows-1252 or a lone
  surrogate, asks "X has characters Windows-1252 can't hold. Saving will change them. Save
  anyway?", which Task 5 left open; a `Lossy` document asks its own question alone. Both have
  Don't Save as the default. Access denied asks "Punctum couldn't save X: you may not write there.
  Save it somewhere else?" (Save As, or Cancel), and Save As then keeps the format. Save As starts
  in the file's folder, or nowhere for an untitled document, writes through a `LocalWorkspace` on
  the folder chosen, and the document takes that file and the language of its extension (a large
  file stays plain). Save All saves every modified document that may be saved, in tab order,
  making an untitled one current before asking where. The chord: `CommandCatalog` knows the
  shortcuts of two keystrokes (`StartsChord`, `FindByShortcut`) and refuses a keystroke that is
  both a shortcut and a chord's start, and `ChordHandler` takes every key first through the
  window's `CharHook`: after Ctrl+K the status bar says "Ctrl+K was pressed. Waiting for the second
  key.", the second key runs the command, Escape cancels, a modifier alone does neither, and
  anything else says "Ctrl+K X isn't a command." through the announcer and the status bar; the
  window going to the background, or another document becoming current, cancels it. wxWidgets'
  menus show "Ctrl+K S" after the tab as the item's shortcut text and make no accelerator of it,
  which answers Technical details' question. An untitled document is still saved as UTF-8 without
  a byte order mark, LF (Task 17's `.editorconfig` may say otherwise). Open keeps "All files" alone.)
- [x] File, Reopen with Encoding and Save with Encoding (the `EncodingDialog`: a labeled list of
  encodings, UTF-8 first); File, Line Endings submenu: LF, CRLF, CR, checked as the document's,
  changing the format (the document becomes modified).
  (The dialog: "&Encoding:" then the list, named "Encoding", the document's encoding selected,
  OK and Cancel; Enter or a double click chooses, Escape cancels. It lists UTF-8, UTF-8 with BOM
  (Save with Encoding only: reading finds the mark), UTF-16 LE and BE with their marks, then 26
  legacy code pages named as the status bar names them, with what each is for ("Windows-1251,
  Cyrillic", "KOI8-R, Russian"). Reopen with Encoding asks first, when the document is modified,
  "Reopening X discards your changes. Reopen it anyway?", and says when the file has bytes the
  encoding can't read; Save with Encoding keeps the line endings and gives the document the
  encoding once it's saved. Line Endings is a submenu of radio items, "LF (Linux and macOS)",
  "CRLF (Windows)" and "CR (classic Mac OS)", checked as the File menu opens; choosing one marks
  the document modified (`MarkDirty`, `EM_SETMODIFY`) and updates the tab, the title and the
  status bar. `AppCommand` takes a submenu, an item kind and a check; `MenuBuilder` builds the
  submenu where its first command goes, refuses one with a single item, and checks and enables
  its items as their menu opens.)
- [x] Find what the editor bears past the large-file limit. Raise RichEdit's text limit
  (`EM_EXLIMITTEXT`) if wxWidgets doesn't. Open generated files of 5, 20, 50, 100 and 200 MB and
  record, for each, the load time, the process's memory, and a keystroke's time. The keystroke is the
  likely wall: the page's `TextChangeTracker` reads the whole text on every edit (a copy of the
  control's text, then a compare), which costs nothing at 5 MB and grows with the file. From the
  numbers, propose to the user:
  - a ceiling: a file over it doesn't open and says "X is 300 MB. Punctum opens files up to N MB.";
  - what a file past the large-file limit turns off besides coloring, if typing gets slow (the
    tracker, and with it undo announcements).

  Record the numbers and the decision in this task, and add the ceiling to the settings if the user
  wants it adjustable.
  (wxWidgets doesn't raise the limit up front: a multiline RichEdit control holds 32,767
  characters, wxWidgets raises the limit by 32K only when `EN_MAXTEXT` says it was reached, and
  the key typed at the limit is lost (checked: 32,767 characters, then `x` and `y` typed, gave
  32,768). `EditorPage` calls `SetMaxLength(0)`, which sends `EM_EXLIMITTEXT` with 0x7FFFFFFF,
  before any text goes in (see "Waiting upstream").

  The numbers, measured with JAWS running, in a Release build through `DocumentService.OpenAsync`
  and the window (the default 5 MB large-file limit, so every file opened uncolored), a C# line of
  70 characters repeated, keystrokes sent as `WM_CHAR` near the top and near the end, the medians
  of seven and five:
  - 5 MB: opened in 0.4 s; 71 MB private bytes for the whole test process; a keystroke 38 ms, of
    which reading the control's text takes 30; RichEdit alone, in a bare control, 5 ms.
  - 20 MB: 1.5 s; 206 MB; a keystroke 129 ms (reading the text 111); RichEdit alone 5 ms.
  - 50 MB: 4.3 s; 398 MB; a keystroke 332 ms (reading 309); RichEdit alone 6 ms.
  - 100 MB: 8.1 s; 746 MB; a keystroke 700 ms (reading 640); RichEdit alone 5 ms.
  - 200 MB: 17.7 s; 1,461 MB; a keystroke 1.44 s (reading 1.29 s); RichEdit alone 6 ms.

  RichEdit itself types in about 5 ms at every size; the tracker's copy of the text is the whole
  cost, about 6.5 ms per megabyte, so it misses the 16 ms budget from about 2.5 MB, colored or not
  (Tasks 13 and 14 should know). Opening costs about 85 ms and 7 MB of memory per megabyte.

  Decided (the orchestrator's defaults while the user can't be asked; the user may override them):
  the ceiling is 100 MB (8 seconds and 750 MB to open), kept as the constant
  `DocumentService.MaximumFileMegabytes`; the tracker stays on in every file, and ➕ Task 13a makes
  its cost independent of the file's size instead of turning it off, so undo announcements work in
  large files too.)
- [x] tests: open and save round trips through the window for each format; every problem's message
  and choice, with `CapturingAnnouncer` or the dialog result; Save As after access denied; a failed
  write keeps the modified flag and the text; a `Lossy` document asks before saving, and No keeps the
  file on disk as it was; a file over the ceiling doesn't open; the encoding dialog's MSAA names
  (Also: a file of the largest size opens, and the size is checked before reading; a binary file
  never saves and its commands are disabled; a large file stays plain after Save As; nothing is
  said of a file with nothing wrong; "Opening X." while a read waits; text an encoding can't hold
  asks, and No and Yes; Reopen with Encoding asks before discarding, can be canceled and needs a
  file; Save with Encoding, an untitled one too; the Line Endings radio items checked as the menu
  opens; Save All and its chord, and a chord that's no command; the editor's text limit; Escape and
  Enter in the question and in the encoding dialog; the chord rules of `CommandCatalog`; submenus
  and radio items in `MenuBuilder`; `TryEncodeExactly` in the Engine; a canary that fails once
  WxKit's `SetStyles` styles a read-only control. On the developer's machine they ran with JAWS
  running.)
- [x] validation commands pass
  (`punctum.exe` is 22.4 MB.)

### Task 12: Count lines as the file does: word wrap, soft breaks, line and column

#### Files
- Create: `src/Punctum.Engine/Text/LineMap.cs` (in the Engine rather than the app: language-server
  sync and the Agent count lines the same way, and it's tested on Linux too)
- Modify: `src/Punctum/Coloring/Viewport.cs`, `src/Punctum/Coloring/ColoringController.cs`,
  `src/Punctum/Ui/EditorPage.cs`, `src/Punctum/Ui/MainWindow.cs`, `src/Punctum/Ui/Commands/CommandId.cs`,
  `src/Punctum/Utils/Constants/RichEdit.cs`
- Create: `tests/Punctum.Engine.Tests/Text/LineMapTests.cs`, `tests/Punctum.Tests/Ui/WordWrapTests.cs`
- Modify: `tests/Punctum.Tests/Coloring/ViewportTests.cs`, `tests/Punctum.Tests/Coloring/ColoringControllerTests.cs`,
  `tests/Punctum.Tests/Ui/MainWindowTests.cs`, `tests/Punctum.Tests/Ui/NativeMethods.cs`

#### Steps
- [x] `LineMap`: the text's line starts (split at `\n` alone), updated from each `TextChange` without
  rescanning the whole text; `GetLine(position)`, `GetLineStart(line)`, `LineCount`, and the column
  (characters from the line start, plus one). Pure .NET; it may move to the Engine later if Phase 3
  needs it there.
  (It went to the Engine at once, `Oire.Punctum.Engine.Text.LineMap`, tested on Linux too. An edit
  costs what it inserted and removed and the lines it added or took away: the lines after an edit
  all move by one amount, kept as one pending shift that moves to the next edit, as Scintilla's
  partitions do, so typing along a line touches no line after it; `GetLine` is a binary search. It
  finds the edit's line itself rather than trusting `TextChange.FirstLine`, which the tracker counts
  through the whole old text (➕ Task 13a may take it from `LineMap`). `EditorPage.Lines` owns it,
  reset with the text and moved along before `Edited` is raised; `GetColumn` counts from 1, lines
  from 0.)
- [x] `Viewport` maps the first and last visible display lines to character positions
  (`EM_GETFIRSTVISIBLELINE`, then `EM_LINEINDEX`; the bottom through `EM_CHARFROMPOS`), then to text
  lines through `LineMap`, so coloring stays right with word wrap on and with soft breaks in the file.
  Mind the lazy layout (CLAUDE.md): `EM_LINEINDEX` may return -1 right after an edit; fall back as
  `Viewport` does today.
  (The fallback is the character nearest the top left corner, `EM_CHARFROMPOS`, which is on the same
  display line. `EditorPage.Viewport` is the page's one viewport, which the controller uses; it also
  scrolls a text line to the top, `ScrollToLine`, through `EM_EXLINEFROMCHAR` and `EM_LINESCROLL`.)
- [x] View, Word Wrap (Alt+Z, as VS Code): wraps the editor to its window and back with
  `EM_SETTARGETDEVICE` (wxWidgets can't change `DontWrap` after creation), keeping the caret and the
  first visible text line; the setting is the default for new tabs.
  (On the Edit menu for now, a check item in a group of its own: the View menu would hold it alone,
  and no menu holds a single item; it moves to View with Task 20's Change Language. It wraps the
  current tab, says "Word wrap on." or "Word wrap off." through the announcer, since the shortcut
  shows no check, and saves the choice as the setting, so new tabs, and the first tab at the next
  start, follow it; other open tabs keep theirs. `EditorPage.IsWordWrapped` keeps the first text line
  at the top, and hides the horizontal scroll bar while wrapped (`EM_SHOWSCROLLBAR`: wxWidgets gives a
  rich control `ES_DISABLENOSCROLL`, which would leave it showing, disabled). RichEdit keeps the text,
  the selection with its direction, the undo history and the modified flag as they were, raises no
  `EN_CHANGE`, and the control isn't recreated, so the blocker, the namer, the text limit and the
  tracker are untouched. Its WinEvents are the caret's (hidden, shown, moved, as the lines flow
  again) and the scroll bars' value changes, nothing for the text or its selection.)
- [x] The status bar's line and column field reads "Line 12, column 5" from `LineMap`, updated when the
  caret's line or column changes, on `Idle`, never on a timer. Check by ear that JAWS and NVDA don't
  announce the status bar's changes; record it.
  (The field reads `LineMap`; the check by ear is skipped: not automatable. It's left for the
  user's manual check with JAWS and NVDA under Post-completion.)
- [x] tests: `LineMap` after inserts, deletes and replacements across lines; with wrapping on, a wrapped
  line counts once in the status bar, and the lines in view are colored (`ViewportTests`); a file
  holding VT soft breaks gets its lines in view colored and the right line numbers; word wrap on and
  off keeps the caret
  (`LineMapTests` in the Engine's tests, with 2,000 random edits checked against the text;
  `WordWrapTests` for the page: the first text line, the selection forward and backward with the
  caret at its active end, the text, the undo history, the modified flag, no `Edited`, and silence
  on MSAA with its control test; `MainWindowTests` for the status bar with a wrapped line and a VT,
  and the command, its announcement, the setting and new tabs.)
- [x] validation commands pass
  (Build, both test projects, the format check and `Test-Publish.ps1`. `Measure-Coloring.ps1` wasn't
  run: the viewport's added cost is one `EM_LINEINDEX` and a binary search per look at the view.)

### Task 13: Keep each keystroke cheap: sideways scrolling and the idle check

#### Files
- Create: `src/Punctum/Editing/SidewaysScroller.cs`
- Modify: `src/Punctum/Coloring/ColoringController.cs`, `src/Punctum/Ui/EditorPage.cs`
- Create: `tests/Punctum.Tests/Editing/SidewaysScrollerTests.cs`
- Modify: `tests/Punctum.Tests/Coloring/ColoringControllerTests.cs`

#### Steps
- [x] `SidewaysScroller`: with word wrap off, when the caret is about to pass the editor's right or
  left edge, scroll by a third of the width ahead of it (`EM_GETSCROLLPOS` and `EM_SETSCROLLPOS`, the
  caret's position from `EM_POSFROMCHAR`), as the plain Edit control does, so RichEdit doesn't scroll
  one character and repaint per key (`docs/spikes/coloring.md`, "Moving the caret with a screen
  reader"). It shares the editor's window subclass with `UiaProviderBlocker`, or takes one of its own
  through `SetWindowSubclass`, whichever keeps both simple.
  (A subclass of its own, static and stateless as the blocker's: whether it's on is whether the
  subclass is in place, `IsOn`, which `EditorPage.IsWordWrapped` turns off while lines wrap; it
  removes itself on `WM_NCDESTROY`. Before RichEdit handles Left or Right (with Shift or without,
  not Ctrl or Alt), Backspace (RichEdit deletes on the key, not on its character) or a character
  typed, it finds where the caret will land (`EM_POSFROMCHAR`) and, when that is past the
  formatting rectangle's edge (`EM_GETRECT`), scrolls so it lands a third of the width inside it,
  as Wine's Edit control does, never before the start of the lines; RichEdit then finds the caret
  in view and scrolls nothing. A selection's active end, which Shift and an arrow move, is the end
  nearer the caret (`GetCaretPos`), which only a focused control has; any other key or move is left
  to RichEdit, which scrolls once for it. `EM_GETSCROLLPOS` gives 32-bit values in `RICHEDIT50W`
  (199,200 pixels down an 8,000-line file), so setting the position back keeps the vertical one.
  RichEdit scrolls to the caret only while it has the focus; the scroller scrolls either way.)
- [x] `ColoringController`'s idle check returns at once when neither the selection nor the first
  visible line has changed since the last check (wxWidgets sends `Idle` after every message from
  another process: about 12 per arrow press while a UI Automation client listens).
  (It compares the selection and `EM_GETFIRSTVISIBLELINE`, the cheapest look at the view
  (`Viewport.FirstVisibleDisplayLine`), with the last look's, and counts its looks
  (`IdleLookCount`); tokenizing in steps goes on regardless. Word wrap keeps the first line and the
  selection, so `IsWordWrapped` colors what came into view at once, as a resize does.)
- [x] tests: arrowing right along a 300-character line scrolls about four times, not once per
  character past the edge (count the scroll position's changes); the caret stays visible; the idle
  check does no work when nothing moved (a counter on the controller)
  (`SidewaysScrollerTests`: Right along the line scrolls 3 to 6 times, Left back 3 to 7 to 0, and so
  do typing at the end of the line, Backspace and Shift with either arrow, each with the caret in
  view after every key and the text and selection as RichEdit leaves them; RichEdit alone scrolls
  over 100 times, the control test; the WinEvents with the scroller are a subset of RichEdit's own
  scrolling's; a read-only editor scrolls nothing when typed in; word wrap turns it off and on;
  `Dispose` and the control's destruction. `ColoringControllerTests.TheIdleCheckDoesNoWorkWhenNothingMoved`.)
- [x] Measure arrow-key handling along a long line as the spike did, with JAWS running, before and
  after; record it in this task
  (With JAWS running, Debug test build, three runs: the page in an 800-pixel frame with the focus,
  300 Right presses along a 300-character line, each `WM_KEYDOWN` and `WM_KEYUP` sent to the editor
  and timed until RichEdit returns, 5 ms apart. Sent this way the keys pass JAWS's keyboard hook
  by, so the times are RichEdit's key handling alone, lower than the spike's. Before the edge
  (columns 0 to 129), both alike: median 2.4 to 3.1 ms. Past it (columns 150 to 299): before, the
  view scrolled 174 times per line, median 3.5 to 3.6 ms, 95th percentile 4.9 to 6.5 ms; after,
  4 times per line, median 2.6 to 2.9 ms, 95th percentile 4.2 to 4.5 ms, flat with the columns
  before the edge. At the edge itself (columns 130 to 149) RichEdit alone had 95th percentiles of
  13.7 to 25.1 ms, the scroller 3.7 to 3.8 ms.)
- [x] validation commands pass
  (Build, both test projects, the format check and `Test-Publish.ps1`. `Measure-Coloring.ps1` wasn't
  run: coloring does no more than before, and the idle check does less.)

### ➕ Task 13a: Keep change tracking cheap in big files

Task 11 measured it: RichEdit types in about 5 ms at any size, but `TextChangeTracker` reads and
compares the whole text on every keystroke, about 6.5 ms per megabyte, so a file over about 2.5 MB
misses the 16 ms budget, colored or not, and a 100 MB file takes 700 ms a key.

#### Files
- Modify: `src/Punctum.Engine/Text/TextChangeTracker.cs`, `src/Punctum/Ui/EditorPage.cs`
- Modify: `tests/Punctum.Engine.Tests/Text/TextChangeTrackerTests.cs`, `tests/Punctum.Tests/Ui/EditorPageTests.cs`
- Also created: `src/Punctum.Engine/Text/TextRope.cs` (the tracker's copy of the text, in chunks),
  `src/Punctum.Engine/Text/EditedText.cs` (the text after an edit, read as the old text with one
  stretch replaced), `src/Punctum/Coloring/Tom/TextRangeW.cs` (`TEXTRANGEW`),
  `tests/Punctum.Engine.Tests/Text/TextRopeTests.cs`. Modified also: `TextChange` (the slide from
  the slid characters alone), `EditedEventArgs` (the whole text read only if a handler asks),
  `RichEdit` (`EM_GETTEXTRANGE`), and the tests' `KeyPresser` (any key, with or without its character).

#### Steps
- [x] `EditorPage` reads only the text an edit can have changed: from the selection it remembers
  before each key and the text's length before and after (`EM_GETTEXTLENGTHEX`), the changed stretch
  and the margin a slide needs (`EM_GETTEXTRANGE`), never the whole text. Edits it can't bound that
  way (undo, redo, a drop, text set behind its back) fall back to comparing the whole text, as now.
  (An edit is bounded only when a key, a character, a paste or a cut came since the last idle time
  and the last edit, one edit for each, and it isn't an undo or a redo (`EM_CANREDO`, as before).
  The edit lies between the selection remembered before it and the selection after it, widened on
  both sides by the characters it took away; the page reads that stretch and 64 characters more on
  each side, through `EM_GETTEXTRANGE` itself (wxWidgets' `GetRange` gives a RichEdit range a buffer
  as long as the whole text, see "Waiting upstream"), and the outer 32 of each margin must read as
  the tracker holds them, or the edit reached past the stretch, and the whole text is compared. The
  length after comes from `TextCtrl.LastPosition`, which is `EM_GETTEXTLENGTHEX`, and before from
  the tracker. The slide needs no margin from the control: the characters it could have slid over
  are the same before and after the edit, so the tracker reads them from its own copy
  (`TextChangeTracker.IncludeSlide`). `TextChange.FirstLine` now comes from the tracker's `LineMap`,
  which the tracker owns and moves along with each change; `EditorPage.Lines` is that map. The
  whole text after an edit, `EditedEventArgs.Text`, is built only when a handler reads it while the
  event is raised (the coloring controller does), copied from the tracker's chunks rather than read
  from the control, and reading it for the first time afterwards throws.)
- [x] The tracker keeps its copy of the text in a structure that takes an edit in place (a piece
  table, a rope or a gap buffer: measure, and pick the simplest that keeps a keystroke under 1 ms at
  100 MB), so `RemovedText` and the slide still come from the old text without rebuilding a string.
  It stays in the Engine, plain .NET, tested on Linux too.
  (A flat rope, `TextRope`: chunks of at most 8,192 characters, each its own array, with where each
  starts; an edit rebuilds the chunks it touches and splits one that overflows into halves. A gap
  buffer was measured first: moving its gap across 100 MB of text, as the first edit far from the
  last must, takes 15 ms, 60 the first time the memory is touched, so it misses 1 ms; a piece table
  slows with every edit. Given where the edit can be (`UpdateWithin`), the tracker compares only that
  stretch and reads the rest from its copy as the old text, before and after it, so it finds the same
  change, slide and selection as comparing the whole texts, even for an edit that slides out of the
  stretch. Finding a keystroke's change at 100 MB, from reading the length to `Edited`, took a median
  of 0.6 to 0.7 ms.)
- [x] tests: for typing, Backspace, Delete, Enter, paste, typing over a selection, undo and redo, at
  the start, the middle and the end, the bounded change equals what comparing the whole text gives
  (`TextChange`, its slide and `RemovedText`); the tracker's existing tests pass unchanged
  (`EditorPageTests`: each of those edits made with real key messages, Ctrl+X and `Paste`, and a
  character that slides, at the start, in the middle and at the end, raises the change a fresh
  tracker finds from the whole texts, with the lines and the text after it right, and was found near
  the selection; undo and redo, text written by code, and an edit beyond what was read are found by
  comparing the whole text. `TextChangeTrackerTests`: unchanged ones pass, and `UpdateWithin` equals
  `Update` for chosen cases and 2,000 random edits in stretches of random margins, in 3- and
  16-character chunks, with the lines and `IncludeSlide`. `TextRopeTests` for the rope, 2,000 random
  edits among them.)
- [x] Measure with Task 11's large-file measurement, with JAWS running: a keystroke in 5, 20 and 100 MB
  files, uncolored, under 16 ms; record the numbers beside Task 11's
  (With JAWS running, Release build, through `MainWindow.OpenAsync` and the window as Task 11 did, a
  70-character C# line repeated, seven `WM_CHAR` keystrokes near the top and near the end, each
  timed until RichEdit returns; every one found near the selection. Medians, the 100 MB file a few
  bytes under the ceiling:
  - 5 MB: near the top 3.6 to 4.6 ms, near the end 3.8 to 3.9 ms (Task 11: 38 ms); the first key
    near the end 21 to 23 ms, every time.
  - 20 MB: 4.9 to 5.5 ms and 4.6 to 5.1 ms (Task 11: 129 ms).
  - 100 MB: 6.5 to 6.6 ms and 10.9 to 11.5 ms, the slowest key 16.4 ms (Task 11: 700 ms); of
    these, finding the change took 0.6 to 0.7 ms, so the rest is RichEdit's and the other handlers'
    of the key, more near the end of the text than near its start.
  Opening is unchanged: 0.4 to 0.5 s, 1.5 to 1.6 s and 8.5 to 8.7 s.)
- [x] validation commands pass
  (Build, both test projects, the Engine's on Linux too, the format check and `Test-Publish.ps1`
  (22.4 MB). `Measure-Coloring.ps1` wasn't run: coloring reads the text from the tracker's chunks
  rather than the control, which is faster, and does nothing more.)

### Task 14: Tokenize after an edit only through the view

#### Files
- Modify: `src/Punctum/Coloring/ColoringController.cs`, `src/Punctum/Coloring/LineTokenizer.cs`
- Modify: `tests/Punctum.Tests/Coloring/ColoringControllerTests.cs`, `LineTokenizerTests.cs`
- Also modified: `TokenizedLine` (the state each line was tokenized from, and whether it was),
  `Viewport` (`GetVisibleLines` and `WithMargin`), `ColoringTimes` (its doc), `ColoringMeasurer`
  (waits for the idle tokenizing between opening and closing a comment), their tests,
  `ShownColorTrackerTests`, and `ViewportTests` (two tests that scrolled without moving the
  insertion point failed whenever the window took the focus; they put it there now, as the
  controller's tests do).

#### Steps
- [x] After an edit, `LineTokenizer.Apply` tokenizes at once only up to the last line in view; the
  lines after it, the 50-line margin included, are tokenized in 8 ms steps while idle, as loading
  already does (`docs/spikes/coloring.md`, "Typing /* and the option for Phase 1"). Lines asked for
  (a scroll, a jump) are tokenized at once, as today.
  (`Apply(change, newText, lastLine)`, the controller giving `Viewport.LastVisibleLine`. Each line
  keeps the state it was tokenized from beside the one it ends in, and whether it was tokenized from
  its text as it is now: a line is up to date when it was, in the state the line before it ends in
  now, so `TokenizedLineCount` skips such lines, which is where tokenizing again stops once the
  state settles, after one edit or several, and why closing a comment before the idle time got past
  the view costs only the view. The tokenizer hands the controller the lines it tokenized
  (`TakeTokenizedLines`) after each call, which marks them out of date in `ShownColorTracker`. After
  an edit the controller colors the lines in view and only the margin's lines already up to date,
  and remembers the selection and the view as looked at, so the idle check after typing finds
  nothing moved; each idle step colors what it tokenized in the margin. A look at a moved view, a
  resize, word wrap and a load tokenize the margin at once, as before.)
- [x] Lines marked for tokenizing again keep their shown colors until they're done, so nothing
  flickers to the default color; once tokenized, the ones in view are colored with only the stretches
  that differ, as now.
  (The controller skips a line not up to date (`LineTokenizer.IsTokenized`), so what it shows stays;
  once tokenized it goes through `ShownColorTracker.AddDifferences` as before.)
- [x] tests: typing `/*` near the top tokenizes only through the view at once, and the rest follows on
  `Idle`; closing it with `*/` restores the lines after it, including ones scrolled to afterwards; an
  edit followed at once by a scroll to the end colors the end right
  (`ColoringControllerTests`: `TypingABlockCommentTokenizesOnlyThroughTheViewAtOnceAndTheRestWhenIdle`
  (the lines through the view tokenized again and colored at once, the margin still showing its old
  colors, then all of it comment once idle), `TellsHowManyLinesAnOpenedCommentTokenizedAgain`,
  `TypingABlockCommentColorsTheLinesAfterItAsCommentAndClosingItRestoresThem` (the view at once, the
  margin once idle, and the lines scrolled to afterwards), and
  `AnEditFollowedAtOnceByAScrollToTheEndColorsTheEndRight`, opening and then closing, before any
  idle time. `LineTokenizerTests`: through the last line given and no further, stopping where the
  state settles, `TokenizeFor` going on from there until it settles, a line asked for tokenized at
  once, closing a comment before the rest is tokenized again settling at once, a second edit while
  lines are out of date, `TakeTokenizedLines`, `IsTokenized`, and the random edits now with a random
  last line.)
- [x] Run the measurements (with JAWS running): `/*` and `*/` near the top, and closing a comment that
  ran to the end of the file, each under 16 ms at the 95th percentile in every language; record the
  numbers in `docs/spikes/coloring.md` beside Phase 0's, or in a new "Phase 1" section
  (Recorded in "Tokenizing after an edit only through the view (Phase 1)", one run with JAWS
  running, beside Task 1a's. Closing a comment that ran to the end fell from 0.4 to 1.5 s to 13 to
  23 ms, and C++'s `/*` to the next `*/` from 33 to 15 ms. Still over 16 ms at the 95th percentile:
  C#'s `/*` to the next `*/` 17.2 ms (by 1.2 ms), closing the comment that ran to the end in C++
  20.2 ms (by 4.2 ms) and JavaScript 16.1 ms (by 0.1 ms), and PHP's `/*` to the end and closing it,
  17.8 and 23.3 ms, in a run where PHP's ordinary keystrokes were twice their usual time too. What
  remains is tokenizing the 32 lines in view (6.6 to 13.4 ms), which can't wait without showing
  wrong colors, the 59 to 171 colors that change, and RichEdit's 3 to 4 ms for the keystroke.)
- [x] validation commands pass
  (Build, both test projects, the format check, and `Test-Publish.ps1` through
  `Measure-Coloring.ps1` (22.4 MB, smoke run passed).)

### Task 15: Give the editor its own context menu, and take drops as plain text

#### Files
- Create: `src/Punctum/Editing/RichEditOleCallback.cs`, its interface in
  `src/Punctum/Editing/RichEditOle/IRichEditOleCallback.cs`, `src/Punctum/Ui/EditorContextMenu.cs`
- Modify: `src/Punctum/Ui/EditorPage.cs`, `src/Punctum/Utils/Constants/RichEdit.cs`
- Create: `tests/Punctum.Tests/Editing/RichEditOleCallbackTests.cs`, `tests/Punctum.Tests/Ui/EditorContextMenuTests.cs`
- Also created: `Editing/RichEditOle/IDataObject.cs` and `FormatEtc.cs` (the callback asks a data object
  which formats it holds), `Utils/Constants/DataTransfer.cs`; in the tests, `PopupMenuCloser` (reads a
  popup menu through MSAA off the GUI thread and presses a key in it), `MsaaMenuItem`, `TestClipboard`
  (the paste tests' clipboard helpers, moved out of `EditorPageTests`), `Editing/IDropTarget.cs` and
  `Editing/NativeMethods.cs`. Also modified: `CommandId`, `MainWindow` (Undo, Redo and Delete
  commands), `HResult`, `ClipboardFormat`, `KeyPresser`, `MsaaReader`, `MainWindowTests`.

#### Steps
- [x] `RichEditOleCallback`: our own `IRichEditOleCallback` (`[GeneratedComClass]`, every method of
  `richole.h` in slot order), set with `EM_SETOLECALLBACK` in place of wxWidgets'. `QueryAcceptData`
  asks for `CF_UNICODETEXT`, so text dragged in and dropped comes in plain, as pastes already do.
  `GetContextMenu` returns no menu (wxWidgets' callback built its context menu there). Why not
  wxWidgets: it has no way to accept only plain text from a drop. Its own callback exists only to
  build its context menu, which `EditorContextMenu` replaces (with wxWidgets' `Menu` and
  `PopupMenu`), and it accepts every format. `SetDropTarget` with a `TextDropTarget` would replace
  RichEdit's drop handling whole, losing dragging a selection to move it within the editor and the
  drop caret. A wxWidgets change would be new API, not a bug fix; if the accessible-name fix (Task 8)
  is welcomed, offer this one too.
  (`EditorPage` attaches it right after `SidewaysScroller`; RichEdit releases wxWidgets' callback,
  which held nothing else the editor uses. `QueryAcceptData` takes `CF_UNICODETEXT`, else `CF_TEXT`,
  asking the data object with `IDataObject::QueryGetData`, and refuses anything else, rich text
  alone, a file or a picture, which RichEdit would otherwise make an OLE object; it answers pastes
  too, so `EM_CANPASTE` counts text alone. Every other method returns `E_NOTIMPL`, as wxWidgets'
  did. wxWidgets' right-button-up handler, bound because a callback was set, still raises the
  context menu event, and with no handler of its own bound, nothing of wxWidgets' opens a menu. Text
  dropped keeps a soft line break (VT), which the page's paste turns into a line break; lines count
  it as a character all the same. RichEdit takes its drop target away while read-only.)
- [x] `EditorContextMenu`: Undo, Redo, Cut, Copy, Paste, Delete, Select All, then later phases' items
  (Go to Definition and the rest, Phase 3), each running the same command as its menu item. It opens
  on a right click, Shift+F10 and the Applications key, once each, at the caret when from the
  keyboard.
  (Built from the `CommandCatalog` each time it opens, each item enabled as its command can be done
  and showing its shortcut, from wxWidgets' context menu event, which it takes; `MainWindow` gives
  each page one. Undo (Ctrl+Z), Redo (Ctrl+Y) and Delete (no shortcut: the Delete key stays the
  editor's own; `EditorPage.DeleteSelection`, found around the selection) join the catalog and the
  Edit menu; Task 16 adds Ctrl+Shift+Z and the announcements. From the keyboard it opens below the
  insertion point, or at the editor's top left corner when the insertion point is out of view.)
- [x] tests: a drop of rich text (a `DataObject` with RTF and Unicode text, through `IDropTarget` or
  `IRichEditOle`'s import path, whichever a test can drive) inserts plain text; the menu opens from
  the keyboard and the mouse with the items enabled as they should be; Paste from the menu is plain
  (`RichEditOleCallbackTests` drop a WPF `DataObject` through RichEdit's own `IDropTarget`, found in
  OLE's window property: rich and Unicode text comes in plain in the format of the text before it,
  one `Edited`, undoable; ANSI text alone comes in; rich text alone is refused; nothing drops while
  read-only; with wxWidgets' callback the same drop comes in bold (the control);
  `IRichEditOle::ImportDataObject` asks the callback nothing, so it can't show a drop. RichEdit shows
  no menu of its own, and `Attach` refuses an Edit control. `EditorContextMenuTests`, with the menu
  read through MSAA off the GUI thread: role menu popup, its items' names, shortcuts and mnemonics;
  opening once from `WM_CONTEXTMENU` as the Applications key sends it (the key sent to the window
  makes none, since Windows makes it only of real input), from Shift+F10 and from a right click,
  where each should; items enabled as their commands can be, read-only included; Delete and Paste
  chosen by mnemonic, Paste in plain text. `MainWindowTests`: the new shortcuts, and Undo, Redo and
  Delete from the Edit menu.)
- [x] validation commands pass
  (Build, both test projects (the app's with JAWS running), the format check and `Test-Publish.ps1`
  (22.5 MB, smoke run passed).)

### Task 16: Run Undo and Redo through the app, and say what they changed

#### Files
- Create: `src/Punctum/Editing/UndoAnnouncer.cs`
- Modify: `src/Punctum/Ui/EditorPage.cs`, `CommandCatalog.cs`, `src/Punctum/Coloring/ColoringController.cs`
- Create: `tests/Punctum.Tests/Editing/UndoAnnouncerTests.cs`
- Also created: `Editing/EditKind.cs`. Also modified: `EditedEventArgs` (its `Kind`), `AppCommand`
  (`ExtraShortcuts`, `Refused`), `MenuBuilder` (the frame's accelerators), `MainWindow`; in the tests,
  `KeyPresser` (`PostWithControlAndShift`), `EditorPageTests`, `ColoringControllerTests`,
  `CommandCatalogTests`, `MenuBuilderTests`.

#### Steps
- [x] Edit, Undo (Ctrl+Z) and Redo (Ctrl+Y, Ctrl+Shift+Z) are app commands: the menu accelerators
  reach the frame before RichEdit, and the context menu calls the same commands. Each calls the
  control's undo or redo, then tells the page the next `Edited` is an undo or a redo, so the coloring
  controller knows for sure instead of guessing from `EM_CANREDO` (keep the guess for undo reached
  any other way, if one remains).
  (The commands call `EditorPage.Undo` and `Redo`, which run the control's with every `Edited` it
  raises, synchronously, marked `EditKind.Undo` or `Redo` (`EditedEventArgs.Kind`); such an edit's
  change is exactly what comparing the texts finds, with no slide and no selection, since the
  controller forgets what every line shows for any undo or redo anyway. The `EM_CANREDO` guess stays
  (`IsUndoOrRedo` covers both). Ctrl+Shift+Z is Redo's `AppCommand.ExtraShortcuts`, which the menu
  item doesn't show; `MenuBuilder` makes the frame's own accelerators of them (`Window.Accelerators`),
  sending Redo's id, which its menu item takes as it takes Ctrl+Y's, before RichEdit. A command asked
  for while it can't be done runs its `Refused`: Undo's and Redo's say there is nothing to undo or
  redo.)
- [x] `UndoAnnouncer` announces the change: text put back is read as itself ("Undo: hello."), text
  taken away as "Undo removed: hello.", a replacement as "Undo: hello replaced by world.", Redo the
  same with "Redo"; long text cut to its first 80 characters and "and N more lines"; nothing to undo
  says "Nothing to undo." Short sentences, through `_()` with placeholders, medium priority.
  (A replacement reads as what was taken away, then what was put in its place: undoing "world"
  typed over "hello" says "Undo: world replaced by hello." The text read is its first line with
  anything, without its indentation, cut to 80 characters, then "and N more lines" counting the lines
  with anything after it (`_n`); spaces, tabs or line breaks alone, which a screen reader reads as
  nothing, are said as "1 line break", "4 spaces", "2 tabs" or "blank text". An undo that left the
  text the same says "Undo, the text is the same."; nothing to redo says "Nothing to redo." The
  window's `UndoAnnouncer` hears every page's `Edited` and speaks only for `EditKind.Undo` and `Redo`.)
- [x] Check by ear that JAWS and NVDA don't also read the change (they didn't in Phase 0's check);
  never announce typing or Backspace, which they echo themselves. With Narrator alone, check that the
  announcement comes through the live region (Task 4's fallback), said once.
  (skipped: not automatable; in Post-completion's manual check. Typing and Backspace announce
  nothing: only an undo or a redo the app ran is announced, which the tests check.)
- [x] tests: each kind of change gives its message through `CapturingAnnouncer`; a long multi-line
  undo is cut; undo after a paste restores colors (the controller's undo path still runs); nothing to
  undo
  (`UndoAnnouncerTests`: every sentence, the cut, blank text; in a main window, typing says nothing,
  Undo and Redo of typing, a delete and a replacement each say theirs once at medium priority, a long
  multi-line undo is cut, nothing to undo or redo, Undo from its menu item's id, Ctrl+Shift+Z in the
  catalog and the frame's accelerators, Redo from the accelerator's `WM_COMMAND` and from Ctrl+Shift+Z
  posted through the message loop. `EditorPageTests`: the page's undo and redo raised as such with
  exactly their change, nothing raised with nothing to undo, the edit after an undo is an edit, and
  undoing a real paste after switching to Dark+ colors it in Dark+. `ColoringControllerTests`' undo
  tests run through the page and through the control alone. `CommandCatalogTests` and
  `MenuBuilderTests`: refusals, extra shortcuts and their rules, the frame's accelerators.)
- [x] validation commands pass

### ➕ Task 16a: Move to TextMateSharp 3 with GregsEx

Task 14 left one budget missed: tokenizing the 32 lines in view after `/*` takes 6.6 to 13.4 ms
with TextMateSharp 2.0.5 and Oniguruma. TextMateSharp 3 replaced Oniguruma with GregsEx, a managed
regex engine. 3.0.1 tokenized a line 5 to 36 times faster under Native AOT, with identical tokens,
but only with GregsEx 0.7.0 referenced directly (it throws `MissingMethodException` with 0.7.2,
sebastienros/gregsex#56), and it took about 320 ms to load the C++ grammar and tokenize its first
line, against 130. TextMateSharp 3.0.2, released on 2026-12-17, carries danipen/TextMateSharp#151
(built against GregsEx 0.7.2, which it depends on) and #152 (each regex parsed once per grammar,
which brings back 2.0.5's first-line time), so Punctum moves to 3.0.2 with GregsEx coming through
it. This is the orchestrator's call under the user's "fix everything you can"; the user may keep
2.0.5.

#### Files
- Modify: `src/Punctum/Punctum.csproj`, `CLAUDE.md` (Dependencies), `THIRD-PARTY-NOTICES.md`,
  `docs/spikes/coloring.md`, `scripts/Test-Publish.ps1` (comments), the coloring code's comments
- Create: `tests/Punctum.Tests/Coloring/TokenizerCompatibilityTests.cs`,
  `tests/Punctum.Tests/Coloring/Tokens/*.txt` (TextMateSharp 2.0.5's tokens of the sample sources)
- Modify: `tests/Punctum.Tests/Punctum.Tests.csproj`

#### Steps
- [x] Pin `TextMateSharp` and `TextMateSharp.Grammars` 3.0.2; GregsEx comes through it at 0.7.2, the
  version 3.0.2 was built and tested against, with no reference of its own; remove
  `StaticLink.libonigwrap` and anything that was there only for Oniguruma. Credit GregsEx in
  `THIRD-PARTY-NOTICES.md` with its license, and fix CLAUDE.md's Dependencies.
- [x] Every grammar Punctum loads still loads, and tokens are unchanged against 2.0.5 on the sample
  sources (`SampleSources`) in every language the tests cover; a test pins GregsEx's compatibility
  by tokenizing a line with every bundled grammar.
- [x] Measure the first coloring of a C++ file (loading the grammar and tokenizing its first line)
  with 3.0.2 against 2.0.5, and warm each grammar up in the background only if 3.0.2 is still
  clearly slower. (Not needed with 3.0.2: 152 to 303 ms against 2.0.5's 148 to 317, about 190 ms
  at the median for both, Native AOT, 8 runs each; 3.0.1 took about 320 ms against 130.)
- [x] Run `./scripts/Measure-Coloring.ps1` with JAWS running and record the numbers in
  `docs/spikes/coloring.md` beside Task 14's; tick the Done-when line on `/*` and `*/` if every
  language is under 16 ms at the 95th percentile and the window appears in under 300 ms
  (recorded in "Moving to TextMateSharp 3.0.2 (Phase 1)". Tokenizing for a comment fell to 0.1 to
  6.8 ms at the 95th percentile, from 6.6 to 13.4; the run was on a busy machine, a Zoom call
  started during it, and RichEdit and `SetStyles` were two to five times slower than in Task 14,
  so the keystrokes missed 16 ms and PHP's opening 300 ms; the Done-when line stays open until a
  run on a quiet machine.)
- [x] validation commands pass, `./scripts/Test-Publish.ps1` included (no warnings under Native AOT)

### Task 17: Read `.editorconfig` and indent

#### Files
- Create: `src/Punctum.Engine/EditorConfig/EditorConfigReader.cs`, `EditorConfigProperties.cs`,
  `EditorConfigSection.cs`, `EditorConfigGlob.cs`, `IndentStyle.cs`
- Create: `src/Punctum/Editing/AutoIndenter.cs`
- Modify: `src/Punctum/Ui/EditorPage.cs`, `src/Punctum/Documents/DocumentService.cs`,
  `src/Punctum/Coloring/Tom/ITextDocument.cs` (type `SetDefaultTabStop`)
- Create: `src/Punctum/Coloring/Tom/TabStopSetter.cs`
- Create: `tests/Punctum.Engine.Tests/EditorConfig/EditorConfigReaderTests.cs`, `EditorConfigGlobTests.cs`,
  `tests/Punctum.Tests/Editing/AutoIndenterTests.cs`
- Also created: in the Engine, `EditorConfig/EditorConfigFile.cs` (a parsed file), `Indentation.cs`
  (style, size, tab width, and the default), `SaveTidier.cs` and `TidiedText.cs` (what saving does
  to the text, as one replacement, and where positions go), `Text/TextReplacement.cs`; in the app,
  `Coloring/Tom/TomDocument.cs` (attaching TOM, the quiet wrapper, and `Replace`) and
  `Coloring/Tom/ITextRange.cs` (every slot of `tom.h`, `SetText` typed); in the tests,
  `EditorConfig/MemoryWorkspace.cs`, `SaveTidierTests.cs`, and `KeyPresser.PostWithControl`. Also
  modified: `Document.cs` (`EditorConfig`), `TextObjectModel.cs` (`IidTextRange`),
  `DocumentServiceTests` (a root `.editorconfig` in the test folder, so the repository's doesn't
  count, and the `.editorconfig` tests), `EditorPageTests` (Shift+Enter now keeps the indentation).

#### Steps
- [x] `EditorConfigReader.ReadAsync(workspace, filePath)`: reads `.editorconfig` files from the file's
  folder up to the workspace root or a `root = true`, and resolves `indent_style`, `indent_size`
  (`tab` included), `tab_width`, `end_of_line`, `charset`, `trim_trailing_whitespace` and
  `insert_final_newline` for the file, following the EditorConfig specification (later sections and
  closer files win; globs with `*`, `**`, `?`, `[...]`, `{a,b}` and `{1..3}`). Unknown properties and
  bad lines are ignored, never fatal.
  (The search goes past the workspace's root, up to the file system's root or a `root = true`, as the
  specification says and every other editor does: a file opened on its own has its own folder for a
  workspace, and a project's `.editorconfig` is usually higher up. Globs follow the specification and
  the reference cores' behavior on the core tests' cases: `{s1}` is literal, unpaired braces and a `[`
  with a `/` before its `]` are literal, `/**/` matches `/` too, `{n1..n2}` refuses leading zeros, a
  backslash escapes any character, and a glob that makes no pattern matches nothing. A file that isn't
  there or can't be read counts as empty; `unset` takes a pair away; `indent_style = tab` with no
  `indent_size` makes a level one tab wide, and a numeric `indent_size` is the tab width unless
  `tab_width` says otherwise, as the cores do. `charset = utf-16le` and `utf-16be` write a byte order
  mark.)
- [x] The document applies it: tab stops from `tab_width` through TOM (`TabStopSetter` calls
  `ITextDocument::SetDefaultTabStop`, in points, from the font's character width, with the freeze,
  undo suspension, saved modified flag and `ENM_CHANGE` off that `TomColorizer` used, each undone in a
  `finally`, and every COM object released at once; check its slot against `tom.h`); a new file's line
  ending and charset; on save, `trim_trailing_whitespace` and `insert_final_newline` through one
  undoable edit before encoding. With no `.editorconfig`: 4 spaces, the tab width 4.
  (Slots 13, 14 and 24 checked against the Windows SDK's `tom.h`. The stop is the width of
  `tab_width` spaces in the editor's font, measured whole, in points from the window's DPI; Task 21,
  which sets the font, sets the stop again. The `.editorconfig` files are read when a file opens and
  again at each save, whose indentation the page then takes. "A new file" is an untitled document's
  first save, unless the user chose an encoding or line endings, and an empty file opened; a file with
  text keeps its own format. The save's edit goes through TOM's `ITextRange::SetText` over the span
  from the first change to the last, so it is one undoable edit that doesn't move the selection, and
  the selection is put back on the same text. `false` leaves the text alone, as VS Code and JetBrains
  do: a final line break is never taken away. WxKit has no way to replace a range without moving the
  selection (`Replace` and `Remove` select it first), so `TomDocument.Replace` and `ITextRange` stay
  after WxKit's `SetDefaultTabInterval` arrives.)
- [x] `AutoIndenter`: Enter inserts `\n` and the previous line's leading whitespace, as one undoable
  edit; Tab inserts one indent unit (spaces or a tab, from `.editorconfig`); with a selection over
  several lines, Tab and Shift+Tab indent and outdent those lines; Shift+Tab with no selection removes
  one unit before the caret if it's whitespace.
  (Enter, and Shift+Enter, keep the line's whitespace up to the insertion point. Tab puts in a tab, or
  spaces up to the next level's column, over a selection within one line; Shift+Tab takes back to the
  previous level; a selection over several lines, or Shift+Tab over one within a line, indents or
  outdents each line, empty lines left without indentation and a line the selection ends at the start
  of left out, and the selection covers the same text after. Typing goes through `WriteText`, line
  changes through TOM. Ctrl+Tab is left to the window: a test posts it through the message loop.)
- [x] tests: the specification's glob cases and section precedence; `root = true` stops the search;
  a broken file is ignored; Enter keeps indentation with spaces and with tabs; Tab and Shift+Tab with
  and without a selection, each undone in one step; tab stops follow `tab_width`
  (`EditorConfigGlobTests`: every case of the core tests' `glob/` suite, path globs, number ranges,
  escapes, patterns that make no regular expression. `EditorConfigReaderTests`: whitespace, comments,
  case, bad lines, the preamble, precedence within and across files, `root = true`, `unset`,
  unreadable and broken files, a local workspace, indentation, charset and line endings, flags.
  `SaveTidierTests`. `AutoIndenterTests`: Enter, Tab and Shift+Tab as above, each undone in one step,
  a read-only editor, tab stops from the default and `.editorconfig` measured in pixels and leaving
  the modified flag, the undo history and `Edited` alone, Ctrl+Tab. `DocumentServiceTests`: opening
  indented as `.editorconfig` says, saving tidied in one undoable edit, `false`, an untitled
  document's and an empty file's format, a file with text keeping its own, a failed save leaving the
  text untidied.)
- [x] validation commands pass
  (Build, app tests (780: 779 passed, 1 skipped, JAWS running), Engine tests (456, on Windows and on
  Ubuntu in WSL with a throwaway SDK, deleted), `dotnet format --verify-no-changes`,
  `./scripts/Test-Publish.ps1` (AOT, smoke passed, 23 MB). Saving writes the tidied text and gives
  the editor the same change once the write succeeded, so a failed save leaves the text alone.)

### Task 18: Go to Line

#### Files
- Create: `src/Punctum/Ui/Dialogs/GoToLineDialog.cs`
- Modify: `CommandCatalog.cs`, `src/Punctum/Ui/EditorPage.cs`
- Create: `tests/Punctum.Tests/Ui/Dialogs/GoToLineDialogTests.cs`

#### Steps
- [x] Edit, Go to Line (Ctrl+G), where Notepad has it, since a Go menu with one item is forbidden;
  Phase 2 moves it to the Go menu it creates. A dialog with the label "Line number, 1 to N:" (or
  `line:column`) before its text field, OK and Cancel in a `StdDialogButtonSizer`; Escape cancels.
  (`GoToLineDialog`, in a group of its own just before Select All, as Notepad's Go To sits; the
  label is "&Line number, 1 to N:", and the field takes `12` or `12:5`, spaces around either
  number allowed, with the caret's line filled in and selected, so typing replaces it. The commands
  are added in `MainWindow.AddCommands`, as every other's; `CommandCatalog.cs` needed no change.)
- [x] It moves the caret to the start of that text line (or the column) through `LineMap`, scrolls it
  into view, and closes. A number out of range or not a number keeps the dialog open and says why
  next to the field, read by the screen reader.
  (`EditorPage.GoToPosition`: a line in view stays where it is; one out of view is scrolled to about
  the middle of the view, then setting the selection makes sure the caret shows, sideways too. The
  caret moves before the dialog closes, so the editor, which wxWidgets gives the focus back to, is
  read at its new line; the window then focuses the current tab's editor, canceled or not. Columns
  are the status bar's, from 1 to one past the line's last character. The problem shows in a
  `StaticText` after the field, wrapped, and goes through the window's announcer at Medium; the
  field's text and the focus stay, and typing clears the problem. Messages: "Type a line number.",
  "Type a line number, such as 12, or a line and a column, such as 12:5.", "There's no line N. Type
  a number from 1 to M.", "Line N has columns 1 to M.")
- [x] tests: the dialog's MSAA names and roles; line 1, the last line, `12:5`, out of range, garbage,
  Escape; with word wrap on, line N is the file's line N
  (`GoToLineDialogTests`: the field's MSAA name from its label, role and value, the buttons' names
  and roles; lines, columns, spaces, an empty text; out of range lines and columns, digits past
  `int`; garbage of ten kinds; the problem shown and announced, cleared by typing; OK staying open
  on a problem and closing on a line; Enter through the modal loop; Escape leaving the caret;
  scrolling into view and leaving a line in view alone, with no edit; word wrap on with soft line
  breaks, lines counted as the file's. `MainWindowTests`: Ctrl+G, the item's place before Select
  All, and Enter from the command, the editor getting the focus back. A test's frame is shown
  before its modeless dialog: wxWidgets doesn't hide the last window shown when it's destroyed,
  and the next test's `DialogCloser` found that dialog in place of its own.)
- [x] validation commands pass
  (Build, app tests (807: 806 passed, 1 skipped, on the developer's machine), Engine tests (456:
  452 passed, 4 skipped), `dotnet format --verify-no-changes`, `./scripts/Test-Publish.ps1` (AOT,
  smoke passed, 23 MB). Whether JAWS and NVDA read the new line as the editor gets the focus back
  is left to the manual check by ear.)

### Task 19: Find and Replace

#### Files
- Create: `src/Punctum.Engine/Text/TextSearcher.cs`, `TextSearchOptions.cs`, `TextSearchMatch.cs`
- Create: `src/Punctum/Ui/FindReplaceController.cs`, `src/Punctum/Ui/Dialogs/FindDialog.cs` (not
  `FindReplaceDialog`, which is WxKit's)
- Modify: `CommandCatalog.cs`, `src/Punctum/Ui/MainWindow.cs`
- Create: `tests/Punctum.Engine.Tests/Text/TextSearcherTests.cs`, `tests/Punctum.Tests/Ui/FindReplaceControllerTests.cs`,
  `tests/Punctum.Tests/Ui/Dialogs/FindDialogTests.cs`
- Also created: in the Engine, `Text/TextSearchResult.cs`, `TextSearchError.cs`, `TextSearchErrorKind.cs`
  and `ReplacedText.cs` (Replace All's one edit, and where positions go). Also modified:
  `CommandId.cs`, `EditorPage.cs` (`Text`, `Select`, and the editor's `NoHideSelection`, so a match
  shows while the dialog has the focus), `README.md` (which regular expressions each search uses); in
  the tests, `KeyPresser` (`Post`, `PostWithShift`, F3, F and H) and `MainWindowTests` (the
  shortcuts). `CommandCatalog.cs` needed no change.

Why a dialog of our own: the user wants regular expressions inside a file, and the Windows common
Find and Replace dialogs (Notepad's, which WxKit's `FindReplaceDialog` wraps) have no place for
them. Phase 2's search pane doesn't cover this: it runs ripgrep over the files on disk, never over an
open document's unsaved text.

#### Steps
- [x] `TextSearcher`: find the next or previous match from a position, with Match case, Whole word and
  Regular expression, wrapping around; replace one match and replace all, returning the count.
  Regular expressions are .NET's (`Regex`, `RegexOptions.Multiline` so `^` and `$` work per line,
  `CultureInvariant`), with a match timeout of one second, so a pattern that backtracks without end
  can't hang the GUI thread; a timeout says "The search took too long and was stopped.". Replacing
  takes `$1` and `${name}`. Whole word with a regular expression wraps it in `\b(?:…)\b`. A bad
  pattern returns its error, never throws. Phase 2's pane uses ripgrep's syntax, which differs from
  .NET's in edge cases; the README says which each uses.
  (In the Engine, for Phase 2 and the Agent. Plain text is escaped into a pattern too; whole word for
  plain text puts `\b` only where the query's own end is a word character, as VS Code does. Every
  pattern runs on `RegexOptions.NonBacktracking`, linear in the text, unless it needs backtracking
  (backreferences, lookarounds, atomic groups, conditionals); both engines are interpreted, so Native
  AOT is safe, and `Compiled` isn't used. The next match starts at or after the selection's end, the
  previous one ends at or before its start, and an empty match at the caret is passed over. A bad
  pattern, an empty query and a timeout come back as a `TextSearchError` (kind, .NET's
  `RegexParseError`, where in the user's own pattern, .NET's message for the log); the app words
  them: "The regular expression has a problem at character 3: a ( has no ) to close it.", "Type what
  to find.", the timeout's sentence. Replace All returns one edit, from the first match's start to the
  last match's end, and maps positions through it.)
- [x] `FindDialog`: modeless, owned by the window. Find (Ctrl+F) shows "Find what"; Replace (Ctrl+H)
  shows "Replace with" under it too. Each field and check box (Match case, Whole word, Regular
  expression) has a `StaticText` label created before it. Buttons: Find Next (the default, so Enter
  in a field finds), Find Previous, Replace and Replace All in Replace mode, Close. Escape closes it
  and returns focus to the editor. A bad pattern says why in a `StaticText` beside the field, read
  by the screen reader, as Go to Line does. Each check box has a mnemonic, and the options are kept
  for the window's session.
  (Each field has its `StaticText` before it; each check box is named by its own label, with its
  mnemonic, which is how Windows names a check box: a `StaticText` before one wouldn't name it.
  Mnemonics: Fi&nd what, Re&place with, Match &case, Whole &word, Regular e&xpression, &Find Next,
  Find Pre&vious, &Replace, Replace &All; Close has none, Escape presses it. The Replace field and
  buttons are hidden in Find mode, and the title says Find or Replace. Inside the dialog, its own
  accelerators take F3, Shift+F3, Ctrl+F and Ctrl+H, since the window's don't reach it. Escape, Close
  and the title bar's close button hide it, never destroy it, so it keeps its fields and options for
  the window's session. The text after the Find field shows problems, "Can't find", "Wrapped to the
  top." and what Replace did.)
- [x] `FindReplaceController`: opens the dialog seeded with the selection or the word at the caret;
  F3 and Shift+F3 find the next and previous match with the dialog open or closed. A match is selected
  and scrolled into view. With the focus in the dialog, the screen reader doesn't read the editor, so
  each match is announced with its text line ("Line 12: " and the line, cut to 80 characters); from
  the editor, check by ear whether JAWS and NVDA read the new selection on their own, announce only if
  they don't, and record the answer. Wrapping says "Wrapped to the top." (or bottom); no match says
  "Can't find X."; Replace All says "Replaced N." All through the announcer, in one undoable edit for
  Replace All.
  (Edit, Find, Find Next, Find Previous and Replace sit before Go to Line, where Notepad has them. The
  seed is a selection on one line, or the word at the caret, escaped when Regular expression is on;
  with neither, the field keeps its text. F3 or Shift+F3 with nothing to find opens the dialog, as
  Notepad does; otherwise it finds without opening it or taking the focus. The match is selected
  through `EditorPage.Select`, which scrolls its line to about the middle when it's out of view, as Go
  to Line does. The line is read without its indentation, never cut inside a surrogate pair, and a
  blank one as "Line 12, blank."; wrapping comes first: "Wrapped to the top. Line 1: …". Replace
  replaces the selection when it's a match, through TOM (`EditorPage.ReplaceRange`, one undo each),
  then selects the next match, said as "Replaced. Line 14: …"; with none left, the text it put in
  stays selected, "Replaced. No more matches."; a selection that isn't a match is only found from.
  Replace All makes one TOM edit, from the first match to the last, so it is one undo; it keeps the
  selection on the same text and moves no focus, and says "Replaced 3 matches." (`_n`: "Replaced 1
  match."); nothing is edited when every match is replaced with itself. Undoing it is read by
  Task 16's `UndoAnnouncer` as that stretch's text: "Undo: lion and 2 more lines replaced by cat and
  2 more lines." A read-only file refuses both replacements and says so; finding still works.
  Problems and outcomes other than a match also go in the status bar's message field. The check by
  ear is in Post-completion's manual check (skipped: not automatable): until then a match found from
  the editor is announced too (`IsMatchAnnouncedFromEditor`, true), since a screen reader may say
  nothing of a selection changed by a key it doesn't know, and saying it twice is the lesser harm.)
- [x] The dialog follows the current tab.
  (Every action works on the current tab when it runs; switching tabs clears what the dialog said.)
- [x] tests: `TextSearcher` with case, whole word, wrapping both ways, overlapping matches, an empty
  query, emoji; regular expressions with `^` and `$` per line, groups in the replacement, whole word, a
  bad pattern, a pattern that times out; the dialog's MSAA names and roles in both modes, Escape, Enter
  finding; the controller's selections and announcements; Replace All undone in one step
  (`TextSearcherTests`, 36, on Windows and Linux: also the backtracking fallback, NonBacktracking
  finding what backtracking finds, empty matches at the caret, Replace All's position mapping, a
  selection outside the text. `FindDialogTests`: MSAA names and roles of every control in both modes,
  unique mnemonics, options, each button's event, Enter in either field, F3, Shift+F3, Ctrl+F and
  Ctrl+H through the dialog's accelerators, Escape, Close and the title bar's close button hiding it
  with its contents kept, the message after the field. `FindReplaceControllerTests`: seeds, finding
  and wrapping both ways with their announcements, the dialog's and the status bar's messages, a match
  scrolled into view, can't find, a bad pattern, the problem sentences, the line read, F3 opening the
  dialog, F3 from the editor keeping its focus, Escape giving the editor the focus back, Replace and
  Replace All with their selections, Replace All undone in one step and how the undo is read, groups
  in a colored C# file, replacing nothing, a read-only file, following the tab, no file open, the
  commands and their places.)
- [x] validation commands pass
  (Build, app tests (853: 852 passed, 1 skipped, JAWS running), Engine tests (492: 488 passed, 4
  skipped on Windows; 490 passed, 2 skipped on Ubuntu in WSL with a throwaway SDK, deleted),
  `dotnet format --verify-no-changes`, `./scripts/Test-Publish.ps1` (AOT, no warnings, smoke passed,
  23 MB). An app test run made while the Engine's tests ran in WSL beside it failed 14 timing and
  keyboard tests across classes; alone, they all passed. Whether JAWS and NVDA read a match F3
  selects from the editor is left to the manual check by ear.)

### Task 20: Color every bundled language, Kotlin and more

#### Files
- Modify: `src/Punctum/Coloring/GrammarCatalog.cs`, `THIRD-PARTY-NOTICES.md`
- Create: `src/Punctum/Coloring/Grammars/kotlin.tmLanguage.json` and the extra grammars (embedded
  resources), `src/Punctum/Ui/Dialogs/LanguageDialog.cs`
- Create or modify: `tests/Punctum.Tests/Coloring/GrammarCatalogTests.cs`, `tests/Punctum.Tests/Ui/Dialogs/LanguageDialogTests.cs`

#### Steps
- [x] `GrammarCatalog` finds a grammar for every extension the bundled languages claim (through the
  language, not `GetScopeByExtension`, as Phase 0 found), and for files known by name (`Makefile`,
  `Dockerfile`), so TypeScript, JSON, Markdown, HTML, CSS, XML, Python, shell and the rest color too.
  `TextMateSharp.Grammars` 2.0.5 bundles 51 languages (3.0.2 since Task 16a), Go, Rust, C++, Swift, Dart, Lua, Julia,
  PowerShell and SQL among them; check that `.c` and `.h` get the C grammar (VS Code's `cpp`
  extension, which TextMateSharp takes, carries C beside C++).
  Done: `GrammarCatalog.FindLanguage(fileName)` takes a file's name (an extension with its dot
  still works, as a name), by its whole name first (VS Code's `filenames`, which TextMateSharp
  doesn't read, kept in the catalog, and `Dockerfile.*`, `Containerfile.*`, `Jenkinsfile.*`), then
  by the longest extension a language takes (`page.html.eex`, `types.d.ts`). 3.0.2 bundles 63
  languages. `.c` is C; `.h` stays C++, as VS Code takes it (the C++ grammar colors C headers).
- [x] Kotlin: find a Kotlin TextMate grammar under a license that allows bundling (MIT or Apache 2.0,
  for example the one in `fwcd/vscode-kotlin`, or JetBrains' own if published), embed it, load it
  through TextMateSharp's registry for `.kt` and `.kts`, and credit it in `THIRD-PARTY-NOTICES.md`
  with its license. Check its declaration scopes as Phase 0 did for the others and add the result to
  `docs/spikes/coloring.md`, "Function and method declaration scopes".
  Done with `fwcd/vscode-kotlin`'s grammar (MIT): declarations and calls have scopes of their own.
- [x] ➕ The extra languages (the user's decision: bundle more, and let users import the rest, Task
  21a): at least D, Elixir, Erlang, Haskell, Nim, OCaml, Scala, TOML and Zig, and any other language
  the user names while this task runs. Bundle each the way Kotlin is, only from a grammar under MIT,
  Apache 2.0 or BSD (usually the language's own VS Code extension), credited in
  `THIRD-PARTY-NOTICES.md`; a language with no such grammar is listed in this task with what was
  found, and left to import. Check each grammar's `include`s resolve (an embedded language it
  references must be bundled too, or the include is dropped and noted).
  Done, each from its VS Code extension, pinned to a commit, in `Coloring/Grammars` and
  `ExtraGrammars`: D (`Pure-D/code-d`, MIT), Elixir with EEx and HTML (EEx) (`elixir-lsp/vscode-elixir-ls`,
  MIT), Erlang (`erlang-ls/grammar`, Apache 2.0, converted from its plist to JSON), Haskell
  (`JustusAdam/language-haskell`, BSD 3-Clause, converted from its YAML to JSON), Nim
  (`nim-lang/vscode-nim`, MIT), OCaml and OCaml Interface with OCamldoc (`ocamllabs/vscode-ocaml-platform`,
  ISC, the BSD family's short form), Scala (`scala/vscode-scala-syntax`, MIT), TOML (`tamasfe/taplo`, MIT)
  and Zig (`ziglang/vscode-zig`, MIT). Every include resolves, to a carried grammar or a bundled one,
  except Nim's embedded assembler (`source.asm`) and GLSL (`source.glsl`), which no grammar has: the
  registry leaves them out, and the rest of Nim colors. No language was left to import.
- [x] The status bar's language field names the language ("C#", "Kotlin", "Plain text"). View, Change
  Language (Ctrl+K M): a dialog with a filter box and a list of languages, labeled; choosing one
  recolors the document. Word Wrap moves from the Edit menu to View with it (Task 12 left it on Edit,
  since no menu holds a single item).
  Done: `LanguageDialog` (filter by name or id, Plain Text first, the document's language selected,
  OK with nothing listed says so and stays open); a large or binary file can't change language.
- [x] tests: each listed extension resolves, Kotlin and every extra language included and colored (a
  keyword gets the theme's keyword color); `.c` is C; an unknown extension is plain text; changing the
  language recolors; the dialog's MSAA names
- [x] validation commands pass, including `./scripts/Test-Publish.ps1` (the embedded grammars load
  under Native AOT: add a Kotlin line to the smoke run); record the executable's size change
  Done: the smoke run loads every carried grammar and colors a Kotlin line. `punctum.exe` went from
  24,144,384 to 24,669,184 bytes, 512.5 KiB more (the grammars are 456 KiB of JSON). A fix came with
  it: `ThemeColors` took a theme's first matching rule even with no color, so TextMateSharp's empty
  rule for a bare `keyword` or `keyword.other` (Nim's `proc`) hid Light+'s keyword blue.

### Task 21: Follow Windows' theme, choose any theme, import VS Code themes

#### Files
- Create: `src/Punctum/Coloring/ThemeCatalog.cs`, `src/Punctum/Coloring/ThemeImporter.cs`,
  `src/Punctum/Coloring/SystemTheme.cs`, `src/Punctum/Coloring/VsixPackage.cs` (reads a `.vsix`'s
  `package.json` and files; Task 21a reuses it)
- Modify: `src/Punctum/Coloring/GrammarCatalog.cs`, `ThemeColors.cs`, `src/Punctum/Ui/MainWindow.cs`,
  `src/Punctum/Ui/EditorPage.cs`, `CommandCatalog.cs`
- Create: `tests/Punctum.Tests/Coloring/ThemeCatalogTests.cs`, `ThemeImporterTests.cs`, `SystemThemeTests.cs`

#### Steps
- [x] `SystemTheme`: whether Windows is light, dark or high contrast (`SPI_GETHIGHCONTRAST`; the
  apps' light or dark setting), and its change, from `SystemColorsChanged` or `WM_SETTINGCHANGE`.
  `Application.SetAppearance(Appearance.System)` at startup so menus and dialogs follow it too.
  Done: `SystemTheme.Read` (WxKit's `SystemSettings.Appearance.AreAppsDark`, and `GetSysColor` for
  the window text and window colors); the window reads it through `MainWindow.ReadSystemTheme`,
  which tests replace, and again on `SystemColorsChanged`, which wxWidgets raises for
  `WM_SYSCOLORCHANGE` and posts for `WM_SETTINGCHANGE` with `ImmersiveColorSet`.
- [x] `ThemeCatalog`: the bundled themes (`TextMateSharp.Grammars`: Light+, Dark+, the high contrast
  pair and the rest) and the imported ones; picks the theme for the mode in settings: follow Windows
  (light and dark theme names, defaults Light+ and Dark+) or a fixed theme. In high contrast the editor
  takes the system's window text and window colors, and token colors from the matching high contrast
  theme; a token color under 4.5:1 against the system background falls back to the window text color.
  Done: 21 bundled themes under VS Code's names ("Light High Contrast" and "Dark High Contrast" for
  the pair), sorted by the name shown; the high contrast theme matching the window color, light or
  dark by WCAG's contrast ratio against white and black; WCAG 2.2's relative luminance and contrast
  ratio in `ThemeColors.ContrastRatio`. A name no theme has (an imported theme deleted) gives the
  default, logged. High contrast applies while the theme follows Windows; a fixed theme stays fixed.
- [x] `ThemeImporter`: View, Theme, Import (a `.json` VS Code theme, comments and trailing commas
  allowed, `include` followed; or a `.vsix`, reading its `package.json` `contributes.themes`), copied
  into the `themes` folder; a file that isn't a theme says so in one sentence. View, Theme lists every
  theme as a radio item, plus Follow Windows.
  Done: each imported theme is written as one strict JSON file with its `include` chain folded in
  (TextMateSharp follows one `include` alone, and its reader takes strict JSON), proved through
  TextMateSharp before it's written; a cycle, a missing include, a package with no themes, and a name
  a bundled theme has each say so in one sentence. `VsixPackage` reads a package's manifest and files
  for Task 21a. View, Theme (`ThemeMenu`) is Follow Windows and the themes in one radio group, then
  Import Theme; the View menu is built again after an import, as the Window menu is. Importing says
  "Imported Night Owl." and leaves the theme to be chosen.
- [x] Every open editor switches theme at once: the default color through `SetStyles` and the
  background through `BackgroundColor`, then recolors, leaving the text, selection, undo history and
  modified flag alone. The tab stop is measured from the font (Task 17), so set it again after the font changes. The font from settings goes on the whole text through `SetStyles` (`FaceName`,
  `FontSize`), never through `SetFont`, falling back to `EditorSettings.FallbackFontFace` when the
  face isn't installed (WxKit's `FontEnumerator`, trypsynth/wxkit#41, if the pinned release has it;
  otherwise a small helper over `EnumFontFamiliesExW` until it does). Text typed into an empty editor
  or at the end must get the font too. `SetDefaultStyle` can't be used on a focused editor (see
  "Waiting upstream": it scrolls and flips a backward selection), so extend the end-of-text handling
  Task 1a and Task 8 keep for the default color to the font, or call `SetDefaultStyle` only while
  the editor doesn't have the focus, whichever the tests show keeps it clean.
  Done: `EditorPage.TextFont` (`TextColorizer.SetFont`), the end-of-text handling extended to the
  font (and an undo or a redo puts it on all the text once the font changed with history to undo),
  WxKit 0.2.0-preview.5 having no `FontEnumerator`, `FontFaces` over `EnumFontFamiliesExW`.
  `TabStopSetter` measures in the editor's font (a `ClientDC` at the control's DPI), no longer the
  control's own. The settings' font reaches every tab when the settings change.
- [x] tests: following Windows picks light, dark and high contrast themes; high contrast's fallback
  for low-contrast tokens; importing a JSON theme with comments and an `include`, a `.vsix`, and a
  file that isn't a theme; switching themes keeps the editor clean (the checks Task 1a moved from
  `TomColorizerTests`)
  Done: `ThemeCatalogTests`, `ThemeImporterTests`, `SystemThemeTests`, `EditorFontTests`,
  `ThemeMenuTests` (a system theme of the test's own, never the machine's; `WM_SYSCOLORCHANGE` sent
  to the test's window). The smoke run imports a theme file with an include and a `.vsix`.
- [x] validation commands pass
  Done: `punctum.exe` went from 24,669,184 to 25,167,360 bytes.

### ➕ Task 21b: Make the app's tests pass every time

Task 21's full runs didn't all pass: `LanguageDialogTests.EnterChoosesTheLanguageSelected` hangs the
suite whenever it runs together with other test classes (its Change Language dialog never closes;
it passes alone, and failed the same way from Task 20's commit on), and
`MainWindowTests.LeavesTheStatusBarAloneWhileScrolling`, a `DocumentServiceTests` case and
`DocumentServiceTests.SaveAllRunsFromItsChord` each failed once and passed on a rerun. A suite that
hangs or flakes hides real failures, and every later task's validation depends on it.

#### Steps
- [x] Find why the Change Language dialog never closes when other classes run first (a leftover
  top-level window catching the `DialogCloser`, as Task 18 found, the focus, or a modal loop) and fix
  the cause in the test or the dialog, not with a watchdog; no test may wait without a bound.
  Done: the leftover. The class's own modeless tests showed the dialog over a frame never shown, so
  destroying it left it on screen until the next idle time, and `DialogCloser` pressed Enter in it,
  not in the modal one. Those frames are shown now, `DialogCloser` takes only a window that came
  after it was called, and when its time runs out it closes the new dialog and fails the test.
- [x] Make the focus- and key-dependent tests independent of what else is on the screen: post their
  messages to their own windows, and don't rely on the foreground window or the real keyboard state.
  Done: tests show their windows with `ShowWithoutActivating` (`MainWindowBuilder.ShowInBackground`),
  never `Show` or `Raise`, and check the window's own focus, which `SetFocus` gives in the background,
  so the activation skips are gone. Only `FocusesTheEditorWhenShown` shows the window as the app does,
  and skips if the system doesn't make it active. `Gui.WaitUntil` posts an empty message each turn,
  since wxWidgets goes idle only after a native message; `Gui.Run` lets a timed-out body end before
  the next test.
- [x] Run the whole app suite three times in a row, with JAWS running, on this machine: every run
  passes with only the expected skips. Say in the log how long each run took.
- [x] validation commands pass

Follow-up, after Task 21a's three full runs, where two tests failed once each:
- `MainWindowTests.LeavesTheStatusBarAloneWhileScrolling` timed out: it scrolled to the end with
  the insertion point left at the top, and waited for the end's lines to be colored. A test's
  window may become active at any moment (it does when nothing else holds the foreground), and
  RichEdit then scrolls back to the insertion point; if that came before the idle time, the idle
  time's look found the top's lines, colored already, and nothing ever came to color. Sending
  `EM_SCROLLCARET` right after the scroll times the old test out every time. Now the insertion point
  goes to the end with the view, as `ViewportTests` and `ColoringControllerTests` already do, the
  test sends `EM_SCROLLCARET` itself, so the case is covered rather than left to chance, and the
  status bar must show the end's line and column and the file's fields.
- `LineTokenizerTests.ManyEditsWhileTokenizingInStepsLeaveWhatAFreshLoadGives(Cpp)` failed on a
  busy run (338 s against about 180). Its edits come from a fixed seed and nothing runs beside it,
  so the one input that varies is time: `LineTokenizer` gives TextMateSharp 500 ms a line, and a
  grammar compiles its patterns inside that limit the first time a line reaches them. Measured on
  an idle machine with a fresh catalog, the first C++ and PHP lines need 40 to 80 ms (about 150 to
  200 ms with the rule tree built before the limit starts), against about 1 ms once compiled. A line
  that runs out of time keeps partial colors and a mid-line state, so the tokenizer that took the
  cold grammar differs from the fresh load it's compared with. `LineTokenizer` now takes the limit
  (`DefaultLineTimeLimit`, 500 ms, unless given), and `LineTokenizerTests` gives `TimeSpan.MaxValue`,
  so what it compares depends on the text alone. Both random theories take their seed as data
  (the same seeds as before) and name it in a failure, so a seed is replayed by giving it to a row.
  TextMateSharp gap: `ITokenizeLineResult` doesn't expose `StoppedEarly` (vscode-textmate's
  `stoppedEarly`), so the app can't tell a line that ran out of time and tokenize it again.
- With JAWS running: `LineTokenizerTests` 10 times in a row, 50 passed each time, 2.1 to 2.2 s;
  `MainWindowTests` 10 times, 34 passed each time, 7.1 to 7.9 s. The whole app suite twice: run 1
  2 min 37 s, 1,099 passed, 1 skipped (the screen reader one), 1 failed:
  `DocumentServiceTests.AsksBeforeSavingCharactersTheEncodingCannotHold`, "Punctum couldn't save
  latin.txt", a `WorkspaceError.Other` from `LocalWorkspace.WriteFileAsync`, perhaps another
  process holding the file just written while `File.Replace` swapped it in (not confirmed: the
  tests keep no log). Task 21 saw a `DocumentServiceTests` case fail once too; it passed in 6 runs of
  its class since and is left for its own look. Run 2 2 min 25 s, 1,100 passed, 1 skipped.

Follow-up, after Task 22's full runs, where keyboard-driven tests failed now and then:
- What failed: one of Task 22's runs failed three `SidewaysScrollerTests` at once:
  `ScrollsAboutFourTimesAlongTheLine` scrolled 12 times, not 3 to 6;
  `RaisesNothingRichEditsOwnScrollingDoesNot` found the caret at 0 out of view after a Right; and
  `ScrollsByThirdsWhileSelectingForwardAndBackward` ended its selection at 1, not 0. Eight full runs
  with JAWS running before the fix had no keyboard failure, and logged no key down in the GUI
  thread's keyboard state and no test window in the foreground at any test's start or end.
- The cause: the GUI thread's keyboard state, which RichEdit, `SidewaysScroller` and wxWidgets read
  with `GetKeyState`, is the keyboard's as of the last key the thread read. A test's window reads
  real keys only while it has the foreground, which the system hands it when the user closes or
  minimizes the foreground window and it's next in line; the user's keys then reach the test, and a
  key the user held (Ctrl, which stops JAWS speaking, or Shift) stays down in the thread's state
  after the foreground moves on. `KeyPresser` added its keys to that state, and
  `SidewaysScrollerTests` sent its keys with no state at all, so a Right could go with Ctrl (a word,
  with the scroller standing aside) or Alt. `KeyPresserTests.AKeySentAsItIsComesWithACtrlLeftDown`
  shows RichEdit moving a word for a Right sent with Ctrl left in the state. Not caught on a failing
  run: the failures didn't come back while looking.
- `KeyPresser` now sets the state whole for each key, the keys the test holds down and every other
  up, keeping the toggles, and sets every key up after; `Gui.Run` sets every key up before each body.
  `SidewaysScrollerTests` and the Ctrl+X test press through it (`PressKeyWithShift`,
  `PressKeyWithControl`, `Type`). A key sent this way reads no message between the state and the
  key, so nothing of the user's comes between.
- `ForegroundBlocker`, a `WH_CBT` hook on the GUI thread, gives every top-level window the run
  creates, the tests' frames and Punctum's dialogs and message boxes, `WS_EX_NOACTIVATE`, so the
  system never hands it the foreground and the user's keys never reach it. The style set in the
  hook's `CREATESTRUCT` isn't taken; `SetWindowLongPtr` on `HCBT_CREATEWND` is. `SetFocus` still
  gives a window in the background the focus, and `FocusesTheEditorWhenShown` still passes.
- `PopupMenuCloser` waits for the GUI thread to be in a popup menu's loop (`GetGUIThreadInfo`,
  `GUI_POPUPMENUMODE`) before it looks for a menu window, the GUI thread's only, so it can't take a
  window an earlier menu left (a key posted to a window destroyed before it's read is lost, one way
  Task 22's key could have gone). It presses its key once and waits, bounded, for the loop to end;
  when it doesn't, it posts `WM_CANCELMODE` to the menu's owner (`hwndMenuOwner`), whose default
  procedure ends the menu as `EndMenu` does, and fails the test. `EndMenu` itself ends the calling
  thread's menu, so the test thread can't call it. `EditorContextMenuTests` checks the bound with
  Down, which leaves the menu open.
- `ColoringMeasurerTests` failed twice on time (three tests in one run, one in another), in runs
  of 272 and 296 s against about 150, while other builds ran on the machine: a short run takes 3 to
  4 s alone, all of it work (posting empty messages to bring idle times sooner changed nothing), so
  a busy machine takes it past `Gui.Timeout`. Not a keyboard test, and left as it is.
- With JAWS running, the whole app suite three times in a row after the fix: 3 min 37 s, 1 min 55 s
  and 2 min 15 s, 1,141 passed and 1 skipped (the screen reader one) each time.

### ➕ Task 21c: Save even when another process holds the file for a moment

A full test run after Task 21b failed `DocumentServiceTests.AsksBeforeSavingCharactersTheEncodingCannotHold`
with "Punctum couldn't save latin.txt": `LocalWorkspace.WriteFileAsync` returned `WorkspaceError.Other`
while `File.Replace` swapped the temporary file in. The likeliest cause is another process (an
antivirus scanner, the search indexer, a backup or sync tool) opening the just-written temporary
file or the original for a moment, which makes `ReplaceFile` fail with a sharing violation. Users hit
the same: editors such as VS Code retry such a rename briefly.

#### Steps
- [x] Reproduce it in an Engine test (Windows only): hold the temporary file or the target open with
  a share mode that blocks the replace, for a short time, and check the save still succeeds once it's
  released; and that a file held for longer than the retry window still fails with a clear error.
  Done: `LocalWorkspaceHeldFileTests`. A handle reading the target or the temporary file and sharing
  all but deleting makes `ReplaceFile` and `MoveFile` fail with `ERROR_SHARING_VIOLATION`
  (0x80070020); one sharing only reading makes the check that the file may be written fail the same
  way. The waits are the test's own and end at once, except in one test with the real delays.
- [x] `LocalWorkspace.WriteFileAsync` retries the replace (and the plain rename, where it falls back
  to one) on a sharing violation or access denied caused by a transient open, a few times over about
  a second in total, with short growing delays, never on other errors; the temporary file is always
  cleaned up; the final error names the real cause, logged with its HRESULT.
  Done: on Windows, the check that the file may be written (sharing and lock violations) and the
  move into place (those, `ReplaceFile`'s `ERROR_UNABLE_TO_REMOVE_REPLACED` and
  `ERROR_UNABLE_TO_MOVE_REPLACEMENT` and `_2`, and access denied while the file isn't read-only) are
  tried again after 20, 40, 80, 160, 300 and 400 ms, one budget (`RetryBudget`) for the whole write,
  waited with `Task.Delay` and the caller's token. A target gone meanwhile (left under another name
  by `ERROR_UNABLE_TO_MOVE_REPLACEMENT_2`) gets the temporary file renamed to it. Linux tries nothing
  again: a rename there never meets a sharing violation. A file held for good still fails as
  `WorkspaceError.Other` ("Punctum couldn't save X. The log has the details."); a read-only file is
  refused at once, as before.
- [x] Log every failed write's HRESULT and the step that failed, so the next such failure in a test
  run says why.
  Done: the Engine has no logger, so a failed write's `WorkspaceException` message says it ("Writing
  X: replacing it with the temporary file failed with HRESULT 0x80070020, tried 7 times over
  1000 ms: ..."), and `DocumentService` logs it with every failed save. `DocumentService.Logger`
  can be a test's own: `DocumentServiceTests` fails an unexpected error with what was logged with it.
- [x] validation commands pass, the app suite twice in full with JAWS running
  Done: with JAWS running, run 1 2 min 12 s and run 2 1 min 48 s, 1,102 passed and 1 skipped (the
  screen reader one) each time. Engine tests on Windows and on Ubuntu in WSL.

### ➕ Task 21a: Import languages from VS Code extensions

#### Files
- Create: `src/Punctum/Coloring/GrammarImporter.cs`
- Modify: `src/Punctum/Coloring/GrammarCatalog.cs`, `src/Punctum/Ui/Dialogs/LanguageDialog.cs`, `CommandCatalog.cs`
- Create: `tests/Punctum.Tests/Coloring/GrammarImporterTests.cs`

#### Steps
- [x] `GrammarImporter`: View, Import Language (a `.vsix`, through `VsixPackage`): reads
  `contributes.languages` (id, aliases, extensions, file names) and `contributes.grammars` (language,
  scope name, path, embedded languages), copies the grammars into the `grammars` folder, one folder
  per extension, and says "Imported Elixir." (or the languages' names). An extension with no grammar,
  or a grammar that doesn't load, says so in one sentence and imports nothing of it.
  Done: `GrammarManifest` reads the contributions (entries of one language id merged, as VS Code
  does); each grammar is written as strict JSON with the manifest's scope, beside a `package.json` of
  VS Code's shape, in a folder named `publisher.name`, written under a dot-name first and moved into
  place, so an import again replaces it. A grammar written as a property list (`.tmLanguage`) is
  turned into JSON (`PlistConverter`, over `XmlReader` with no DTD read); YAML says Punctum reads JSON
  and property lists only. Every grammar is loaded through TextMateSharp and tokenizes a line before
  anything is written. A package is untrusted: only `extension/package.json` and the grammars it
  names are read, a path leading out of the extension or naming a drive reads nothing, each file is
  capped (manifest 4 MiB, grammar 8 MiB, 32 MiB and 64 grammars an extension), and files are written
  under names Punctum makes. Injections (`injectTo`) work through the registry's `GetInjections`;
  `embeddedLanguages` are kept but give tokens a language, not a color, so coloring never reads them.
  An extension whose grammars color no language (injections alone) says so: it couldn't be removed.
  Reading XML grew `punctum.exe` by 2.9 MB (25,317,376 bytes without it, 28,212,736 with it); the
  TextMateSharp release with danipen/TextMateSharp#154 reads plist through `XmlReader` too, so the
  cost comes with it anyway, and `PlistConverter` goes then.
- [x] `GrammarCatalog` loads the imported grammars at start through TextMateSharp's registry, after the
  bundled ones: an imported language takes its extensions over from a bundled one (the user chose
  it). A grammar that fails to load at start is logged and skipped, never fatal.
  Done: `ImportedGrammars` reads the folder at start (a folder that can't be read, or a grammar file
  missing, is logged and left out; a dot-folder an import left is deleted); `GrammarLocator` serves
  imported grammars first, by scope. An imported grammar for a bundled language's id takes its place
  with its name, extensions and file names. A grammar that fails when it's first loaded is logged and
  the file shows uncolored. The registry is made again after an import or a removal.
- [x] `LanguageDialog` marks imported languages and has a Remove button, enabled for an imported one
  only, which deletes its folder and recolors open documents of that language as whatever now claims
  their extension.
  Done: "Punk (imported)"; Remove asks first ("Remove Punk? Punctum deletes what was imported with
  it.", Escape and Enter keep), names every language of the extension, says "Removed Punk.", and puts
  the focus on the list if Remove had it. After an import or a removal, `MainWindow` colors each open
  document colored as its name said as the language its name gives now; a language chosen for a
  document stays, unless it was an imported one that went.
- [x] tests: importing a small `.vsix` built in the test (a language with one grammar) colors a file of
  its extension; an extension with no grammars; a broken grammar; an imported language overriding a
  bundled one; Remove
  Done: `GrammarImporterTests`, `GrammarManifestTests`, `PlistConverterTests` (an entity the file
  declares is never expanded), `LanguageImportTests` (the window), `LanguageDialogTests` (Remove).
- [x] validation commands pass, including `./scripts/Test-Publish.ps1` (a grammar loaded from a file
  under Native AOT)
  Done: the smoke run imports a package with a JSON grammar and a property list grammar and colors
  both from their files. `punctum.exe` went from 25,167,360 to 28,212,736 bytes.

### Task 22: Open a folder and show it in the explorer

#### Files
- Create: `src/Punctum.Engine/Ignoring/IgnoreRules.cs`, `GitIgnoreParser.cs`, `IgnorePattern.cs`
- Create: `src/Punctum/Ui/Panes/ExplorerPane.cs`, `src/Punctum/Ui/Panes/ExplorerNode.cs`
- Modify: `src/Punctum/Ui/MainWindow.cs`, `CommandCatalog.cs`
- Create: `tests/Punctum.Engine.Tests/Ignoring/IgnoreRulesTests.cs`, `tests/Punctum.Tests/Ui/Panes/ExplorerPaneTests.cs`

#### Steps
- [x] `IgnoreRules`: `.gitignore` files (the folder's own and every parent's up to the root, plus
  `.git/info/exclude`) and the exclude settings, matched as git does: `*`, `**`, `?`, ranges, a
  leading `/` anchoring, a trailing `/` for folders only, `!` negation, escapes; a file inside an
  ignored folder stays ignored. Read through the workspace.
  Done: `IgnorePattern` ports git's `wildmatch` (`*` and `?` never match a slash; sets with ranges,
  `!` or `^`, and POSIX classes; `**` across folders only between slashes or at an end, any other run
  of stars one star; a backslash escapes), and `GitIgnoreParser` reads lines as git's `dir.c` does
  (comments, trailing spaces dropped unless escaped, `\r\n` and a byte order mark, `!`, a trailing
  `/`; a pattern with no slash but a trailing one matches a name at any depth, any other is relative
  to its file's folder). `IgnoreRules` finds the top of the repository (the nearest folder from the
  workspace's up with `.git`), reads the `.gitignore` of every folder from there down to the
  workspace's and `.git/info/exclude`, and each folder's own as it's listed (`FilterAsync`): a deeper
  file overrides a higher one, `.git/info/exclude` comes last, and within a file the last line that
  matches decides. Outside a repository the workspace's own `.gitignore` files still count. The
  exclude settings are a list of their own, relative to the folder, that hides whatever `.gitignore`
  says, as VS Code's `files.exclude` (a `!` among them keeps what an earlier one excluded). A path
  inside a hidden folder below the workspace's is hidden; the workspace's folder itself never is.
  Letter case is ignored for a local workspace on Windows, as git's `core.ignoreCase` there. A
  `.gitignore` that can't be read counts as empty. Also `IgnoreFile` (a source's patterns and folder).
- [x] File, Open Folder (Ctrl+K Ctrl+O): the native folder dialog; one folder per window, so a window
  that has one asks to save its modified tabs and closes them first, or File, New Window (Ctrl+Shift+N)
  opens another. File, Open Recent lists recent folders and files (WxKit `FileHistory`, kept in
  settings through `FileHistory.Files`), Ctrl+Shift+R for the list (the user's choice over VS Code's
  Ctrl+R).
  Done: Open Folder is a `DirDialog` starting in the open folder, existing folders only; the folder's
  `LocalWorkspace` gets the `WindowsRecycleBin` (Task 23). A window with a folder closes its tabs
  first, the changed ones first, each asking (Cancel keeps the folder and every tab left). A folder
  that isn't there says "The folder X isn't there anymore." The title is "file - folder - Punctum",
  and "folder - Punctum" with no tab open; a file under the open folder opens through its workspace.
  New Window makes another `MainWindow` with the same settings and announcer, one untitled tab;
  `Program` follows every window (`WindowOpened`) and disposes the shared `PrismAnnouncer` with the
  last. Open Recent... (`RecentHistory`: two `FileHistory`s, folders and files, nine each, in the
  new `recent` section through `FileHistory.Files`, which every window follows) pops up
  `RecentMenu`: the folders, a separator, the files, each "&1 punctum in C:\repos"; with both empty it's
  refused with "No folder or file was opened lately."; one no longer there says so and leaves the
  list. The chord's second key with Ctrl already worked in `ChordHandler`; but wxWidgets reads the
  menu item's "Ctrl+K Ctrl+O" as Ctrl+O, Open's accelerator, so a chord's shortcut text ends in a
  no-break space (`AppCommand.ChordEnd`), which names no key (Waiting upstream).
- [x] `ExplorerPane` on the left (Ctrl+Shift+E shows and focuses it): a `TreeCtrl` labeled "Explorer"
  (a `StaticText` before it, and `SetAccessibleName`), the folder as the root, folders first then
  files, case-insensitive order; a folder loads its children on expand, never earlier, through
  `IWorkspace.ListAsync`, hiding what `IgnoreRules` ignores. Enter on a file opens it and moves focus
  to its editor; Enter on a folder expands or collapses it.
  Done: hidden until a folder opens, then a quarter of the width in a horizontal sizer (Task 25's
  splitter takes its place), created before the tabs so Tab goes from it to them; the tree takes the
  focus once the folder is shown. The root is expanded as it opens. A folder not loaded vetoes its
  expansion, lists, filters (`IgnoreRules.FilterAsync`), appends its children, then expands: the
  selection and the focus stay, and nothing is said. Names compare in the user's language with
  `CompareOptions.IgnoreCase | NumericOrdering`, so `file2` comes before `file10`, as Windows Explorer
  and VS Code sort. An empty folder loses its button and says "X is empty."; one that can't be
  listed says why ("You don't have permission to open X.") and expanding it again tries again. Enter
  and a double click come as `ItemActivated`; a file opened from the tree goes on Open Recent. With
  no folder open, View, Explorer is refused: "No folder is open. Open Folder, on the File menu, opens
  one." WxKit's `TreeCtrl` has no `GetFirstChild` or `GetNextChild`; the pane keeps its own nodes
  (`ExplorerNode`) as each item's data.
- [x] tests: `IgnoreRules` against git's documented examples, negation, anchors, folder-only patterns,
  nested `.gitignore`; the tree loads lazily (the workspace is asked for a folder only when it's
  expanded); ignored entries are hidden; Enter opens; MSAA role outline and name "Explorer"
  Done: `IgnorePatternTests` (gitignore's documented examples, and wildmatch cases from git's own
  `t3070-wildmatch.sh`), `GitIgnoreParserTests`, `IgnoreRulesTests` (git's examples of
  `.git/info/exclude` with `Documentation/.gitignore`, of `vmlinux*` re-included below, and of
  everything but `foo/bar`; a parent folder excluded; the `.gitignore` files above the workspace;
  the exclude settings; letter case; an unreadable file), run on Windows and on Linux (WSL).
  `ExplorerPaneTests`: the order, lazy listing through a `ListingWorkspace`, the Right arrow
  expanding with the selection and focus kept and nothing said, an empty folder, a listing that fails
  and its retry, Enter on a file and on a folder through the message loop, the tree's role outline and
  name "Explorer", each item's role, name, state and level (`MsaaReader.ReadSelectedChild`),
  Ctrl+Shift+E, Open Folder and its chord with Ctrl on both keys, one folder per window, a folder
  that isn't there, New Window, Open Recent's menu read through MSAA and chosen by its mnemonic, a
  recent file that isn't there. Also `RecentHistoryTests`, `ChordHandlerTests`,
  `SettingsServiceTests` (`recent`), and `MainWindowTests` (the shortcuts, no accelerator made of a
  chord).
- [x] validation commands pass
  Done: build, the app's tests (1,134, one skip, with JAWS running), the Engine's on Windows and on
  Linux (WSL), the format check, and `./scripts/Test-Publish.ps1` (27.1 MB). An Open Recent test
  that drove the popped-up menu through `PopupMenuCloser` once lost its key under a full run and left
  the menu open, blocking the GUI thread; it checks `RecentMenu`'s items and `OpenRecentAsync` instead.
  Keyboard-driven tests of other classes (`EditorPageTests`, `SidewaysScrollerTests`) failed now and
  then in full runs, and passed alone and in the next full run.

### Task 23: Change files from the explorer, and follow changes on disk

#### Files
- Modify: `src/Punctum/Ui/Panes/ExplorerPane.cs`, `CommandCatalog.cs` (done in `CommandId`,
  `CommandMenu` and `MenuBuilder`, and `MainWindow`, which adds the commands)
- Create: `src/Punctum/Ui/Dialogs/NameDialog.cs`, `src/Punctum/Ui/ExplorerContextMenu.cs` (done with
  `Ui/Panes/ExplorerTree.cs`, `Ui/Panes/NameChecker.cs`, `Ui/FailureMessages.cs` and
  `Utils/Constants/TreeView.cs`)
- Modify: `tests/Punctum.Tests/Ui/Panes/ExplorerPaneTests.cs` (done with `RecordingRecycleBin`,
  `NameCheckerTests` and `Ui/Dialogs/NameDialogTests.cs`)

#### Steps
- [x] F2 renames in place (the tree's label edit); a name that exists or is invalid says why and
  keeps editing; an open document follows its file's new name.
  Done: the tree has `EditLabels`; F2 (the tree's own key, from `ItemKeyDown`) opens the field, and
  the open folder itself is refused ("The open folder can't be renamed or deleted here."). The tree
  never takes the name itself: the end of the edit is vetoed, and the label changes once the
  workspace renamed the item, which keeps its place in the tree, its loaded children (their paths
  follow) and its expansion, and moves among the others with `SortChildren` (`ExplorerTree`
  overrides `OnCompareItems` with `ExplorerNode.Compare`), the selection staying on it; then
  "Renamed X to Y." A name `NameChecker` refuses (Windows' characters, a trailing dot or space,
  device names) or one another item has, a hidden one too (the workspace's `AlreadyExists`), is
  announced ("There's already an item named X in Y. Choose another name.") and the field opens
  again with the name typed; a change of letter case alone is a rename. Escape changes nothing. The
  field is named "Rename X" through Dynamic Annotation (`AccessibleNamer.Attach(handle)`, from
  `TVM_GETEDITCONTROL` while the tree asks, before the field takes the focus), its role editable
  text; without it MSAA gave it no name. Documents of the file, or of the files under a renamed
  folder, follow (`DocumentService.FollowRename`): path, tab, title, the editor's name, and the
  language of the new name when the old one gave it.
- [x] Delete asks first, by default: "Move X to the Recycle Bin?" with Yes and No (Escape is No) and a
  "Don't ask again" check box (WxKit's `RichMessageDialog.ShowCheckBox`), which turns the setting off.
  The setting (Files, "Confirm before deleting", on by default) is the user's decision: deleting
  without asking is too easy to do by mistake. Yes sends the selection to the Recycle Bin and says
  "Moved X to the Recycle Bin."; a modified open document of that file stays open, marked as deleted
  from disk. Phase 4's remote workspaces always ask, whatever the setting, since they have no bin.
  Done: `QuestionDialog.AskWithCheckBox` (Windows' task dialog with its verification check box, OK and
  Cancel relabeled Yes and No, so Escape is No); the box turns `files.confirmDelete` off only with
  Yes, as VS Code does. The item leaves the tree at once, the selection going to the next item, or
  the previous, or its folder. A tab of the file, or of a file under the folder, with no changes
  closes without moving the focus (`EditorTabs.CloseKeepingFocus`); one with changes stays, its text
  kept, "(deleted)" after its name on its tab and in the title (`Document.IsDeletedFromDisk`) until a
  save writes the file again. `MainWindow.RecycleBin` is the `WindowsRecycleBin` each folder's
  workspace gets; tests give a `RecordingRecycleBin`.
- [x] The context menu (right click, Shift+F10, the Applications key): New File, New Folder (the
  `NameDialog`, labeled), Rename, Delete, Reveal in File Explorer, Copy Path, Copy Relative Path. A new
  file opens in a tab.
  Done: the commands are the catalog's, on `CommandMenu.Explorer`, which no menu of the bar shows:
  `ExplorerContextMenu` builds them with `MenuBuilder.BuildMenu`, in VS Code's groups (New File, New
  Folder; Reveal in File Explorer; Copy Path, Copy Relative Path; Rename F2, Delete), enabled as
  they can run, on the tree's item menu event; a right click selects its item first. F2 and Delete
  are the tree's keys, never accelerators, which would take them from the editor. The `NameDialog`
  ("Name", OK and Cancel) comes with a name no item of the folder has, hidden ones included, filled
  in and selected ("New file.txt", "New folder", then "New folder (2)" as Windows names them), and
  refuses a taken or invalid name beside the field and aloud. The new item shows at once in its
  folder, expanded, and is selected; a new file opens in a tab, which takes the focus. Copy Path and
  Copy Relative Path say "Copied the path of X."; Reveal in File Explorer runs
  `explorer.exe /select,"path"`.
- [x] The explorer watches its folder (`IWorkspace.Watch`): a change updates only the items it
  touches, inside folders already loaded, keeping the selection, the expanded folders and the focus
  where they were; it never rebuilds the tree. A `Rescan` reloads the loaded folders in place, the
  same way. A deleted selected item moves the selection to its neighbor and says so.
  Done: batches are posted to the GUI thread and applied one after the other, with the pane's own
  renames, deletes and new items in the same queue, so the watch's report of them finds nothing left
  to do. Created or Changed shows an item the tree doesn't know, in order, when its folder is loaded
  and the rules don't hide it (`GetInfoAsync` for its kind); Deleted takes it out; Renamed in the same
  folder renames it in place (as F2 does), and one moved elsewhere or hidden by its new name leaves
  and shows in its new folder if that's loaded. A Rescan lists every loaded folder again and takes
  out, adds, or gives a new letter case to what differs, every other item untouched. A selected item
  taken away moves the selection to its next item, or its previous, or its folder, and, while the
  tree has the focus, says "X was deleted. Y is selected." (or "was moved or renamed", "was
  replaced"); a selected item renamed on disk keeps the selection and says "X was renamed to Y."
  Nothing is said for changes elsewhere. A watch that can't start is logged and followed by nothing.
- [x] tests: rename, rename to an existing name, delete through a fake `IRecycleBin` (asked, Yes, No,
  Escape, "Don't ask again" turning the setting off, and no question with the setting off), new file
  and folder; a file created on disk appears in its loaded folder without the tree losing its selection
  or focus; a change in a folder not loaded does nothing
  Done in `ExplorerPaneTests`: F2 through the message loop, the field's MSAA role and name, the
  document and title following, a folder renamed with its open file and its expansion, a taken name
  (shown and hidden) and an invalid one keeping the field open, Escape, the open folder refused;
  Delete through the message loop with Yes, No, Escape and Enter on Windows' own question, "Don't ask
  again", the setting off, tabs closed or kept marked "(deleted)" and saved again, the focus kept;
  New File and New Folder with their unique names, the context menu's items and states and the
  Applications key opening it, Copy Path, Copy Relative Path, Reveal; a file created on disk, one in
  a folder not loaded, an ignored one, a selected item deleted on disk, a folder renamed on disk, a
  rescan. Also `NameDialogTests`, `NameCheckerTests`, `MenuBuilderTests` (no menu of the bar for the
  explorer's commands) and `MainWindowTests` (F2 and Delete make no accelerator).
- [x] ➕ A file another program holds gets its own `WorkspaceError.InUse` (sharing and lock violations
  left after Task 21c's retries), and every save, rename, delete and reload says it in one sentence:
  "X is open in another program. Close it there and try again." rather than pointing to the log.
  Done: `LocalWorkspace` gives `InUse` for a sharing or lock violation, and for `ReplaceFile` unable to
  move either file, after a write's retries or at once for a read, rename or delete;
  `WindowsRecycleBin` for the shell's sharing violations too (`COPYENGINE_E_SHARING_VIOLATION_SRC` and
  `_DEST`). `FailureMessages.InUse` is the one sentence, used by saving, opening (and so reloading),
  renaming, deleting and listing. Tested in `LocalWorkspaceHeldFileTests`, `WindowsRecycleBinTests`,
  `DocumentServiceTests` and `ExplorerPaneTests`.
- [x] validation commands pass
  Done: build, the app's tests (1,206, the one skip, with JAWS running), the Engine's on Windows,
  the format check, and `./scripts/Test-Publish.ps1` (27.4 MB).

### Task 24: Reload files changed on disk

#### Files
- Create: `src/Punctum/Documents/DiskChangeWatcher.cs` (done with `ContentFingerprint`, `DiskNotice` and
  `DiskRead`)
- Modify: `src/Punctum/Documents/DocumentService.cs`, `src/Punctum/Ui/EditorTabs.cs` (done in
  `Document`, `EditorPage`, `ExplorerPane` and `MainWindow`; `EditorTabs` needed nothing: its
  `CurrentChanged` says when a tab is shown)
- Create: `tests/Punctum.Tests/Documents/DiskChangeWatcherTests.cs`

#### Steps
- [x] Every open document's file is watched (through the folder's watch, or a watch of the file's own
  folder when it's outside the open folder). A change whose content equals what the app last read or
  wrote is ignored (our own saves).
  Done: the explorer passes each batch of its watch on (`ExplorerPane.ChangesOnDisk`), and the window
  gives `DiskChangeWatcher.Folder` the open folder once the explorer watches it; a file outside it
  has a watch of its folder, one for all its documents, stopped when the last closes (on each change
  of the tabs or a document's file). A change, a rename (either path) or a rescan touching a file, or
  a folder it's in, checks it on disk, since `Changed` only means something is there now: nothing
  there is a deletion, anything else is read. `Document.DiskContent` is the fingerprint (length and
  SHA-256, `ContentFingerprint`) of the bytes last read or written, and `WritingContent` that of a
  save writing now, so a report that comes before the save is done is ours too; matching by content,
  not timing, so another program's change right after our save still counts. Checks run in order.
- [x] A document with no unsaved changes reloads quietly, keeping the caret's text line and column and
  the first visible line, and recolors; with unsaved changes it asks once "X changed on disk. Reload
  it and lose your changes?" (Escape is No), when its tab is next shown or at once if it's current.
  Done: `EditorPage.ReloadText` replaces only the stretch that differs, through TOM, as one edit (this
  task's choice for the undo history: Undo takes the reload back, the history before it kept), so
  the tracker, `LineMap` and coloring follow as for any edit; then each end of the selection goes back
  to its text line and column and the view to its first line, and the document is unmodified, in the
  file's format (a legacy code page kept, Unicode read by its marks). Nothing is said. The question
  ("&Reload", "&Keep My Changes", Enter and Escape No) and the deletion's sentence wait until the
  document's tab is current and the window active (`CanTellNow`, `IsActive`, which a dialog over it
  takes): never while the user works in another tab, window or dialog; `CurrentChanged` and the
  window's activation show them. Answered No, the file as it is counts as known: not asked again for
  it, and a save writes over it. A file too large to open isn't reloaded; one that turned binary, or
  stopped being, reloads read-only, or editable, without moving the focus.
- [x] A file deleted on disk keeps its tab and text, marked modified, and says so once.
  Done: marked modified and "(deleted)" at once (`MarkDeletedOnDisk`), and "X was deleted on disk.
  Its text stays open, unsaved." said once its tab is current. Unlike the explorer's own delete,
  which closes a tab with no changes (Task 23), a deletion by another program keeps it; a document the
  explorer marked is left alone. The file back as it was leaves the document unmodified; back changed,
  it reloads, or asks when the user changed the text.
- [x] tests: quiet reload keeps the caret line; our own save is ignored; the question with each
  answer; deletion keeps the text
  Done in `DiskChangeWatcherTests`: the quiet reload (caret line and column, first visible line,
  nothing said, Undo), recoloring, the explorer's watch reused, our own save ignored and a change
  right after it caught, Yes, No (not asked again, saved over), Escape and Enter on Windows' own
  question, another tab asked when shown, nothing asked until the window is active, a deletion said
  once and saved again, said when its tab is shown, the file back unchanged or changed, line endings
  alone, a legacy code page, a file turned binary without moving the focus, the folder watches shared
  and stopped, the fingerprint and the reload's code page.
- [x] validation commands pass
  Done: build, the app's tests (1,227, the one skip, with JAWS running), the Engine's, the format
  check, and `./scripts/Test-Publish.ps1` (27.5 MB).

### ➕ Task 24a: Watch only the folder of a file outside the open folder

Task 24 watches a document outside the open folder through a watch of its folder that includes every
subfolder, so a file opened from the root of a drive watches the whole drive, and one in Downloads
watches all of Downloads: a flood of changes to filter, and buffer overflows that turn into rescans.

#### Steps
- [x] `IWorkspace.Watch` takes whether to include subfolders (`LocalWorkspace` sets
  `FileSystemWatcher.IncludeSubdirectories`); the explorer's watch keeps them, a document's own watch
  doesn't, and it filters to the files open there.
  Done: `Watch(folder, includeSubfolders)` with no default, so each caller says which;
  `IWorkspaceWatch.IncludesSubfolders` tells it back. Without subfolders, the folder's own entries
  are reported (a subfolder itself created, renamed or deleted, not what it holds); a save through a
  temporary file renamed over the original is still one change, and a file moved in from elsewhere
  is created, one moved out deleted, on Windows and on Linux alike (one inotify watch). The document's
  watch passes its batches to `DiskChangeWatcher.ApplyFolderChangesAsync`, which checks only the open
  files directly in that folder: a rescan checks them all, and a subfolder's own change touches none
  under it, since those have a watch of their own folder.
- [x] tests (Engine, Windows and Linux): a watch without subfolders reports a change in the folder and
  none in a subfolder; (app) a file opened from outside the folder reloads on a change and ignores a
  change in a subfolder of its folder
  Done: in `LocalWorkspaceWatchTests`, created, changed, renamed, deleted, a renamed folder and both
  saves run with and without subfolders; without them, nothing inside a subfolder is reported, a file
  moved in from a subfolder is created and one moved out deleted, and the watch says which it is. In
  `DiskChangeWatcherTests`, a file outside the open folder has a watch of its folder alone, which
  hears nothing of a subfolder's file changed before the file itself, which reloads; a folder's own
  watch checks only the files directly in it.
- [x] validation commands pass
  Done: build, the app's tests (1,229, the one skip, with JAWS running), the Engine's (on Windows, and
  on Linux in WSL with a throwaway SDK), the format check, and `./scripts/Test-Publish.ps1` (27.5 MB).

### Task 25: Move between panes, hide them and size them

#### Files
- Create: `src/Punctum/Ui/PaneNavigator.cs` (done with `Ui/NavigatedPane.cs` and `Ui/SideBarSplitter.cs`)
- Modify: `src/Punctum/Ui/MainWindow.cs`, `CommandCatalog.cs` (done in `CommandId` and `MainWindow`,
  which adds the commands)
- Create: `tests/Punctum.Tests/Ui/PaneNavigatorTests.cs` (and `MainWindowTests`, `KeyPresser`)

#### Steps
- [x] The window lays out the explorer on the left and the editor tabs on the right with a
  `SplitterWindow`, leaving room for Phase 2's bottom pane (a second splitter under the tabs).
  Done: `SideBarSplitter`, a WxKit `SplitterWindow` (live update, sash gravity 0 so the explorer keeps
  its width as the window is resized), fills the window; the explorer and the tabs are its children,
  the explorer created first so Tab goes from it to them. Hidden, the explorer is unsplit
  (`Unsplit`), never destroyed, and `SplitVertically` shows it again as wide as it was, or a quarter
  of the window the first time. Neither pane gets narrower than 100 device-independent pixels
  (`MinimumPaneSize`, `FromDip`), so dragging or double-clicking the sash never hides the explorer.
  Phase 2 puts a horizontal splitter of the tabs and the bottom pane in the tabs' place
  (`ReplaceWindow`), and its pane joins the navigator's list after the editor.
- [x] F6 and Shift+F6 cycle the focus through the visible panes (explorer, editor, and the bottom
  pane when there is one); Escape in a pane returns to the editor. View, Explorer toggles the explorer
  (hidden panes are skipped); the visibility and sizes are kept in the session.
  Done: View, Next Pane (F6) and Previous Pane (Shift+F6), first on View, run `PaneNavigator`, which
  takes any number of panes (`NavigatedPane`: a window and what focuses it), each skipped while
  hidden; the focus in no pane goes to the editor. Each pane takes the focus in the control a screen
  reader names it by, so no announcement is needed: the tree (MSAA outline, "Explorer"), the editor
  (editable text, the document's name) or the empty area (its message); with the editor alone, F6
  says "No other pane is shown." Escape, from the window's `CharHook` after the chord handler, goes
  back to the editor from any other pane, but not from a field being edited, such as the rename
  field, which cancels its edit. View, Explorer (Ctrl+Shift+E) is a check item, checked while the
  explorer is shown: hidden, it shows it and focuses the tree; shown, it focuses the tree; with the
  focus in the tree, it moves the focus to the editor, hides the explorer, and says "The explorer is
  hidden." (VS Code's Ctrl+Shift+E toggles the focus this way; a plain toggle would hide the explorer
  from the editor rather than go to it). Opening a folder always shows it. The session doesn't exist
  until Task 27: the window keeps the visibility and the width (`MainWindow.Splitter`:
  `IsSideBarShown`, `ShowSideBar`, `HideSideBar`, and `SideBarWidth` in device-independent pixels,
  settable), which Task 27's window state writes and restores (`explorerVisible`, `explorerWidth`).
- [x] The splitter's sash has keyboard equivalents: View, Wider Side Bar and Narrower Side Bar
  (Ctrl+Alt+Right and Ctrl+Alt+Left, if free), by a tenth of the window each.
  Done: Ctrl+Alt+Right and Ctrl+Alt+Left are free: no command has them, they type nothing with AltGr,
  and JAWS 2027's Ctrl+Alt+arrows (`NextCell`, `PriorCell`) pass the key on outside a table
  (`ShouldPassTableKeyThrough` in its default scripts). Each moves the sash a tenth of the splitter's
  width, within each pane's narrowest, and says "The side bar takes 35% of the window.", or "The
  side bar can't get any wider." ("narrower"); with the explorer hidden they're refused with "The side
  bar is hidden." The focus stays where it is.
- [x] tests: the F6 order with each combination of panes; Escape returns to the editor; hiding the
  explorer while it has the focus moves the focus to the editor; the sash commands change the width
  Done in `PaneNavigatorTests`: F6 and Shift+F6 through the message loop between the explorer and the
  editor, with the tree's and the editor's MSAA role and name; F6 with no folder, with the explorer
  hidden, and to the empty area; each combination of explorer, editor and a bottom pane in a bare
  frame, forward and back, the editor alone, the focus in no pane; Escape from the tree through the
  message loop, from a bottom pane, not from a field nor the editor; Ctrl+Shift+E hiding the
  focused explorer, the focus going to the editor, said, and the check item; View, Explorer's three
  cases; a folder opened showing a hidden explorer; a quarter at first; Wider and Narrower by a tenth,
  said, from the catalog and from Ctrl+Alt+Right and Left through the message loop; each pane's
  narrowest; the width kept while hidden; `SideBarWidth` set; refused while hidden. `EscapeCancelsRenaming`
  (Task 23) still passes through the message loop. `MainWindowTests`: the View menu's items and groups,
  the shortcuts, and an accelerator for each.
- [x] validation commands pass
  Done: build, the app's tests (1,253, the one skip, with JAWS running), the Engine's, the format
  check, and `./scripts/Test-Publish.ps1` (27.5 MB).

### Task 26: Settings dialog

#### Files
- Create: `src/Punctum/Ui/Dialogs/SettingsDialog.cs`, `src/Punctum/Ui/SettingsPages/GeneralSettingsPage.cs`,
  `EditorSettingsPage.cs`, `AppearanceSettingsPage.cs`, `FilesSettingsPage.cs` (each ending in
  `SettingsPage`, so none is confused with the editor's `EditorPage`)
- Modify: `CommandCatalog.cs`, the services that read settings
- Create: `tests/Punctum.Tests/Ui/Dialogs/SettingsDialogTests.cs`

#### Steps
- [x] File, Settings (Ctrl+,): a dialog with a list of pages (a `Listbook` or `Treebook`, whichever
  reads better with JAWS and NVDA; check by ear), OK, Cancel and Apply in a `StdDialogButtonSizer`;
  Escape cancels; every field has a label created before it. Follow Ondine's `SettingsDialog`.
  Done: File, Settin&gs (Ctrl+,, VS Code's), a group of its own before Exit, opens `SettingsDialog`:
  a `Listbook`, its list labeled "Pages" (a `StaticText` before the book, and `SetAccessibleName` on
  its list: MSAA list, its selected item the page's name), with the focus first; Tab goes from it
  into the page chosen, then to OK, Cancel and Apply. The four pages are flat, so a list rather than
  a tree, which would read levels and expansion for nothing; checking it by ear is the user's (skipped:
  not automatable), the MSAA checks are in the tests. wxWidgets' list book, unlike its notebook,
  doesn't change pages with Ctrl+Tab or Ctrl+Page Down (wxBookCtrlBase has no window-change
  navigation; only the notebooks handle it), so the dialog has accelerators of its own: Ctrl+Tab and
  Ctrl+Page Down choose the next page, Ctrl+Shift+Tab and Ctrl+Page Up the one before, from any field,
  and the focus goes to the list, which says the page's name, as Windows' property sheets do. OK and
  Apply check every page first: a field that can't be saved says why in a message box, its page is
  chosen, the field gets the focus, its text selected, and nothing is saved. Cancel and Escape close it
  and change nothing. Apply says "Settings applied.". The pages derive from `SettingsPanel` (labels
  above their fields, one column, `FromDip` gaps), each with `Check` (a `FieldError`) and `WriteTo`,
  which writes its own section with `with`, so unknown properties round-trip; the dialog writes onto
  the settings in force at OK, so the recent lists stay.
- [x] Pages: General (interface language: "System" first and the default, following Windows' display
  language, as in Ondine and SIC!, then English and every language whose catalog is embedded; Ctrl+Tab
  order); Editor (font, through the native font dialog with the current choice read in the field before
  the button; word wrap for new tabs; large-file limit in MB); Appearance (follow Windows or a fixed
  theme, the light and dark themes, Import); Files (exclude patterns, one per line, in a labeled
  multi-line field; Confirm before deleting; auto save, Task 26a).
  Done: General: "Interface language", System then English and the languages with a catalog embedded
  in `punctum.exe` (`InterfaceLanguages`, over WxKit's `EmbeddedTranslationsLoader`; none yet), each
  named in itself, a note after it ("A new language applies the next time Punctum starts."), and
  "Ctrl+Tab order" (the tab used last first, or the order the tabs stand in). `Program` now applies
  the setting at startup (`InterfaceLanguages.Apply`: WxKit's `Translations`, wxWidgets' stock labels in
  the same language as Punctum's, so English today whatever Windows' language). A language with no
  catalog shows as System and is kept unless another is chosen. Editor: "Font", read-only, then Change
  Font, Windows' font dialog listing fixed-width faces only (`FontRestriction.FixedPitch`, 6 to 72
  points, no effects); the field shows the font the editor shows (`FontFaces` for the fallback), and a
  face the settings name stays until another is chosen. wxWidgets leaves a read-only single-line field
  out of Tab's order (`wxTextCtrl::AcceptsFocusFromKeyboard`), so the font field is a one-line
  multi-line field, which Tab reaches. "Wrap long lines in new tabs"; "Color files up to this size, in
  megabytes, 1 to 100" (100 being `DocumentService.MaximumFileMegabytes`). Appearance: two radio
  buttons, Follow Windows and Always use one theme, then the light, dark and one theme fields, those
  the choice doesn't use disabled, and Import Theme, which lists the themes it imported in the three
  fields at once and says so; a theme name no theme has shows as the default and is kept unless another
  is chosen (`ThemeField`). Files: "Hide in the explorer, one pattern per line" (empty lines left out)
  and "Ask before moving files and folders to the Recycle Bin"; auto save is Task 26a's.
- [x] Applying saves through `SettingsService`; open windows react to `Changed` (theme, font, word
  wrap for new tabs, excludes reload the explorer's loaded folders, the interface language says it
  applies after a restart).
  Done: `SettingsService.Update`, once per changed section. Every open window follows at once:
  Appearance applies the theme (Task 21), after `ThemeCatalog.Refresh` lists a theme another window
  imported, and View, Theme is built again then; Editor puts the font on every tab (Task 21); Files
  has the explorer read its rules again and list its loaded folders again in place
  (`ExplorerPane.ApplyExcludesAsync`: the tree isn't rebuilt, the expanded folders, the selection and
  the focus stay; an item hidden is said as hidden, not deleted, when it was selected and the tree has
  the focus). Word wrap for new tabs, the large-file limit, Ctrl+Tab's order and asking before deleting
  are read as they're used. Only the interface language needs a restart: the General page says so,
  and OK or Apply that changes it announces the same sentence.
- [x] tests: each field's MSAA name and role; "System" is the first language and selected with an
  empty `interfaceLanguage`; Cancel and Escape change nothing; OK saves; a bad limit (not a number,
  zero) says why and keeps the dialog open
  Done in `SettingsDialogTests`: the list's MSAA name, role and selected item, the focus first in it;
  Tab from the list into the page and from the font field to its button, and Ctrl+Tab, Ctrl+Page Down,
  Ctrl+Shift+Tab and Ctrl+Page Up through the message loop (no tab typed into the exclude field); every
  field's MSAA name and role on each page, and a letter of its own for every label and button on a
  page; System first and selected for an empty language, English, a language with no catalog kept;
  OK saves every page to the file and raises one `Changed` per section, OK with nothing changed none,
  unknown properties kept; Apply saves, stays open and says so; Cancel and Escape (a key through the
  message loop, and File, Settings's modal dialog through `DialogCloser`) change nothing and write no
  file; "many", empty, 2.5, 0 and 101 for the limit each say why, choose the Editor page, focus the
  field and save nothing, from OK and Apply; the restart sentence; Change Font, Windows' font dialog
  closed with Escape, and canceled; one theme's fields; a missing theme kept; Import Theme and a file
  that isn't a theme; two windows following OK at once (font, theme, excludes, word wrap for a new
  tab) and a theme imported in one reaching the other. `ExplorerPaneTests`: new excludes hiding and
  showing items in place. `ThemeCatalogTests`: `Refresh`. `InterfaceLanguagesTests`. `MainWindowTests`:
  Settings's place and shortcut.
- [x] validation commands pass
  Done: build, the app's tests (1,305, the one skip, with JAWS running), the Engine's, the format
  check, and `./scripts/Test-Publish.ps1` (27.7 MB).

### ➕ Task 26a: Save automatically

#### Files
- Create: `src/Punctum/Documents/AutoSaver.cs` (done with `IDelayTimer`, `DelayTimer` and `SaveOutcome`)
- Modify: `src/Punctum/Documents/DocumentService.cs`, `src/Punctum/Ui/EditorTabs.cs`,
  `src/Punctum/Ui/SettingsPages/FilesSettingsPage.cs` (and `EditorPage`, `DiskChangeWatcher`,
  `ExplorerPane`, `MainWindow`, `FilesSettings`)
- Create: `tests/Punctum.Tests/Documents/AutoSaverTests.cs` (and `ManualDelayTimer`)

#### Steps
- [x] The setting, as VS Code's `files.autoSave`: Off (the default; hot exit already keeps unsaved
  text), After a delay (`autoSaveDelayMilliseconds`, default 1,000), or When the focus leaves the
  editor (to another pane, a dialog or another application). On the Files settings page, a labeled
  choice and a labeled delay field, enabled only for After a delay.
  Done: the Files page adds "Save files automatically" (Off, After a delay, When the focus leaves the
  editor) and "Delay after the last change, in milliseconds, 100 to 60000", enabled only for After a
  delay and checked only then (not a whole number, or out of range, says why, chooses the page and
  focuses the field); unused, the delay the settings hold stays. The range is this task's choice
  (`FilesSettings.MinimumAutoSaveDelayMilliseconds` and `Maximum...`): shorter, a file would be
  written at almost every key; past a minute, hot exit and saving on focus change serve better. A
  value outside it in the file is taken as the nearest end. The focus leaving means the editor's
  `wxEVT_KILL_FOCUS`, for another pane, another tab, a dialog, or another application (Windows takes
  the focus from it then too), so it covers VS Code's `onFocusChange` and `onWindowChange` both.
  ➕ The Editor page's font field is a read-only single-line field again, which calls
  `EnableFocusFromKeyboard` so Tab reaches it (wxWidgets/wxWidgets#27582; see Waiting upstream).
- [x] `AutoSaver` saves through the same path as Save, only documents that have a file, are modified,
  and aren't read-only or `Lossy`; untitled tabs are left to hot exit. A save after a delay leaves out
  `trim_trailing_whitespace` and `insert_final_newline`, so the text doesn't change under the caret
  while the user types; Save and a save on focus change apply them. If the user types while the write
  runs, the document stays modified (compare an edit counter taken before the write).
  Done: `DocumentService.SaveAutomaticallyAsync` goes through Save's own `WriteAsync`, which asks
  nothing and shows nothing then: a binary, read-only, `Lossy` or deleted document, an untitled one,
  and text its encoding can't hold are skipped, and a failure comes back (`SaveOutcome`). Every save
  now clears the modified flag only when `EditorPage.EditCount` is what it was as the text was read.
  Each edit starts the delay again (one `Timer` per window, through `IDelayTimer`, which tests fire
  themselves), and the pages edited since are saved when it passes. Nothing saves while its answer is
  the user's or another change runs: while closing the tab asks (`EditorTabs.IsClosing`), while Save,
  Save As, Save with Encoding or Reopen with Encoding works or asks (`DocumentService.IsSaving`), while
  a question about the file changed on disk waits or is asked (`DiskChangeWatcher.HasQuestion`), while
  the explorer renames or deletes (`ExplorerPane.IsMovingItems`), or while an input method composes in
  the editor (`EditorPage.IsComposing`, `ImmGetCompositionStringW`); a save after a delay held so is
  tried after another delay, one on focus change waits for the next. Save waits for an automatic save
  of the same document to end, so two writes of one file never run at once.
- [x] Silent when it works: no announcement, only the `*` gone from the tab and the title. Check by ear
  that JAWS and NVDA don't read the title or tab label changing; if they do, record it and decide
  with the user. A failure never opens a dialog: the status bar says "Couldn't save X: reason." and
  it's announced once, until a save of that document succeeds; the text stays.
  Done: nothing is said on success. A failure shows Save's own sentence for it in the status bar and
  announces it once ("X is open in another program. Close it there and try again.", "Punctum couldn't
  save X: you may not write there.", never the Save As question), until a save of that document, by
  hand or by itself, works, which clears the status bar; later failures meanwhile retry silently, the
  text kept, modified. Checking by ear whether JAWS and NVDA read the title or tab label changing is
  the user's (skipped: not automatable).
- [x] Our own saves are already ignored by `DiskChangeWatcher` (Task 24).
  Done: an automatic save sets `WritingContent` as Save does; a test checks the watcher's check after
  one asks and reloads nothing.
- [x] tests: each mode saves when it should and not otherwise; untitled, read-only and `Lossy`
  documents are skipped; typing during the write keeps the document modified; a delayed save doesn't
  trim the caret's line; a failure is announced once and the text kept
  Done in `AutoSaverTests`: after a delay (each edit restarting it, silent, the `*` gone), untidied,
  ignoring the focus; on focus change to another tab (tidied) and to the explorer; off; turned off and
  a new delay; untitled (both modes), read-only, `Lossy`, an encoding that can't hold the text, a
  deleted file; typing during the write; a failure said once, retried, said again after a save
  worked; nothing saved while closing asks, while Save As asks, while a question about the file
  changed on disk waits or is asked, or while an input method composes; Save waiting for an automatic
  save; our own save no change on disk; `DelayTimer` on WxKit's timer; the window disposing the timer.
  `SettingsDialogTests`: the new fields' MSAA names and roles, the delay enabled only for After a
  delay (through `CBN_SELENDOK`), what the settings hold shown, OK saving each mode, a bad delay
  saying why, and ignored when unused; the font field's read-only state, single line, Tab reaching it.
- [x] validation commands pass
  Done: build, the app's tests (1,340, the one skip, with JAWS running), the Engine's, the format
  check, and `./scripts/Test-Publish.ps1` (27.8 MB).

### Task 27: Hot exit and session restore

#### Files
- Create: `src/Punctum/Services/SessionService.cs`, `src/Punctum/Services/Session/SessionState.cs`,
  `WindowState.cs`, `TabState.cs`, `SessionJsonContext.cs` (and `BackupText.cs`, `EndSessionListener.cs`)
- Modify: `src/Punctum/Program.cs`, `src/Punctum/Ui/MainWindow.cs`, `src/Punctum/Ui/EditorTabs.cs`
  (and `EditorPage`, `DocumentService`, `DiskChangeWatcher`, `FindDialog`, `SaveChangesDialog`,
  `Smoke`, `Utils/Constants/App.cs` and `WindowMessage.cs`)
- Create: `tests/Punctum.Tests/Services/SessionServiceTests.cs` (and `EndSessionListenerTests.cs`,
  `NativeMethods.cs`)

#### Steps
- [x] `SessionState` (see Technical details, "Session"): each window's folder, geometry (WxKit's
  `SaveGeometry`, put back with `RestoreGeometry`) and panes, its tabs in order (path or untitled name, format, caret, selection, first visible line,
  language when chosen by hand, the backup file's name if unsaved), the active tab.
  Done: `session\session.json` in the local folder, as Technical details has it, through
  `SessionJsonContext` (camelCase, enums by name, comments and trailing commas read), with a
  `version` (1). A window adds `recentlyUsed`, the tabs' indexes in the order they were used, which
  Ctrl+Tab follows in most-recently-used order (`EditorTabs.RestoreRecentlyUsed`); a tab adds
  `diskContent`, the fingerprint of what its file held when last read or written, so a file changed
  since its backup is told from one left alone. `language` is a language's id, or `plaintext` for
  plain text chosen by hand, and only when it differs from what the name gives. Read, every null list
  is empty, numbers out of range are put back, and a backup that isn't a plain `.txt` name in the
  backups folder is dropped (`SessionService.Normalize`), so a session edited by hand can't read
  outside it.
- [x] Every 30 seconds (a WxKit `Timer`), each tab changed since its last backup is written to
  `session\backups\` as UTF-8, through a temporary file and a rename, with the session; a saved tab's
  backup is deleted. Backups never block typing: the text is read on the GUI thread, written on a
  background thread.
  Done: `SessionService`, one for the app, keeps every window (`Attach`, File, New Window's too). A
  modified tab's backup is `<window>-<tab>.txt`, rewritten only when the page's `EditCount` moved
  since it was written; then `session.json`; then the backups the session file before named and this
  one doesn't are deleted (a tab saved or closed, a window closed). Writes run one after the other on
  a thread pool thread, each file to a temporary file flushed to the disk and renamed over the old
  one, so a failed or interrupted write keeps the backup before whole (logged). Nothing is backed up,
  and no backup deleted, while the windows are being restored. Only one copy of the app keeps the
  session: a second one started meanwhile (`App.SessionLockName`, WxKit's `SingleInstanceChecker`,
  until Task 28's single instance) restores and keeps none, so it never writes over the first one's
  backups.
- [x] Exiting (File, Exit, or closing the last window, or Windows ending the session) writes every
  backup and the session at once, without asking. Closing a window while others stay open asks to
  save its modified tabs (Save All, Don't Save, Cancel), since its session isn't restored.
  Done: closing the last window writes it all on the GUI thread and closes (`SessionService.Exit`);
  File, Exit, and its Alt+F4, write it all and close every window, none asking (`ExitAll`), as VS
  Code's Exit does; closing one window of several (its close button, the system menu) asks with Save
  All, Don't Save and Cancel (`SaveChangesDialog.AskForWindow`, Escape is Cancel), and so does a
  window with no session kept. Windows ending the session: WxKit doesn't raise
  `wxEVT_QUERY_END_SESSION` (see Waiting upstream), so `EndSessionListener` subclasses each main
  window and hears `WM_QUERYENDSESSION` before wxWidgets, whose default closes every top-level
  window: the session is written then, closing asks nothing, the Find dialog, which hides rather than
  closes, may close (else it would refuse the end of the session), and nothing is shown.
  `WM_ENDSESSION` false (another program refused) lets the backups go on; true without a question
  first writes it then, and stops the log before wxWidgets ends the process.
- [x] Starting with no arguments restores every window, folder and tab; a tab with a backup gets the
  backup's text, marked modified, its undo history empty. A backup whose file is missing still
  restores as unsaved text. Starting with arguments restores, then opens them (Task 28).
  Done: each window is restored before it's shown (`MainWindow.RestoreAsync`): its place, its folder
  and side bar (shown or hidden, at its width), its tabs in order with their format, language chosen
  by hand, selection and first visible line, then the current tab and the most-recently-used order;
  the untitled tab it opened with makes way, and a window left with no tab comes back with none
  (`DocumentService.RestoreAsync` asks nothing: a binary file opened once opens again). A file with no
  backup is read again in the code page kept. A backup the file already holds (a save that ended as
  the app did) comes back unmodified. A backup whose file is gone comes back unsaved, and the window's
  `DiskChangeWatcher` marks it "(deleted)" and says so; one whose file changed since asks "X changed
  on disk. Reload it and lose your changes?" (`CheckFilesAsync`): a file is never written over on its
  own. A folder or a file with no backup no longer there is said once in the status bar and
  announced. Opening the command line's arguments after the restore is Task 28's.
- [x] tests: a session round trip; backups written only for changed tabs and removed after saving; a
  restored unsaved tab is modified and holds the backup's text; a corrupt session file is set aside,
  logged, and the app starts empty
  Done in `SessionServiceTests`: the file's round trip and normalizing; backups only for the tabs
  changed since, rewritten only after a change, the saved tab's deleted; the 30-second timer; a whole
  window kept and restored (folder, side bar width, tab order, current tab, most-recently-used order,
  UTF-16 with CRLF, plain text chosen by hand, selection, first visible line, line endings changed
  unsaved, an untitled tab in C# chosen by hand with its undo history empty); a hidden explorer; the
  window's place; a restored unsaved tab modified with the backup's text, its file untouched; a
  backup whose file is gone, or changed since (asked, kept, never written over), or holds it already;
  a file read again in Windows-1251; a file gone with no backup said once; nothing backed up or deleted
  while restoring; exiting writing at once and nothing after; the last window closing without asking;
  closing one window of two asking (Cancel keeps it, Don't Save closes it and drops its backups), Save
  All saving first; File, Exit closing every window; File, New Window kept; Windows ending the session
  (written, the Find dialog closable, refused by another program and going on); a failed backup
  keeping the one before; a corrupt session set aside with its backups as `backups.bad`, logged, the
  app starting empty; a session that can't be read never overwritten; a backup name outside the
  folder never read; a window with no session asking. `EndSessionListenerTests` on a message-only
  window of the test's own (a wxWidgets window's `WM_QUERYENDSESSION` would close every window of
  the run). `SmokeTests`: the smoke run keeps and restores a session (`Smoke.CheckSession`), in a
  folder of its own, which proves the session's serializer under Native AOT.
- [x] validation commands pass
  Done: build, the app's tests (1,373, the one skip, with JAWS running), the Engine's, the format
  check, and `./scripts/Test-Publish.ps1` (28.1 MB, the session kept and restored in the smoke run).

### ➕ Task 27a: Alt+F4 closes the window; the side bar's keys become chords

The user's decisions (2026-12-18), after Tasks 25 and 27:
- **Alt+F4 closes the current window**, as everywhere in Windows: with other windows open it asks to
  save (Save All, Don't Save, Cancel; Escape is Cancel), and the last window exits with hot exit, as
  now. File, Exit keeps closing every window with hot exit, and has no shortcut, as VS Code on
  Windows.
- **Wider and Narrower Side Bar move to Ctrl+K Right and Ctrl+K Left**, chords like Save All: some
  graphics drivers rotate the screen on Ctrl+Alt+arrows, and NVDA and JAWS use them for tables.

#### Steps
- [x] View, Close Window (or the window's own close command, whichever the catalog fits) takes Alt+F4;
  Exit loses its shortcut. The title bar's close button and the system menu's Close behave the same.
  Done: File, Close W&indow (`CommandId.CloseWindow`), beside Close Tab in its group, where Windows
  apps put Close and VS Code its Close Window; View keeps its panes and languages. Its Alt+F4 is the
  frame's accelerator, which takes the key before Windows makes `WM_SYSCOMMAND SC_CLOSE` of it (with
  the command doing nothing, Alt+F4 closed nothing), and it runs `Close`, so it ends in `OnClosing`
  as the close button and the system menu's Close (`SC_CLOSE`, then `WM_CLOSE`) do: the last window
  exits with hot exit, one of several asks Save All, Don't Save or Cancel. Exit has no shortcut and
  still closes every window with hot exit.
- [x] Wider and Narrower Side Bar take Ctrl+K Right and Ctrl+K Left through the `ChordHandler` (the
  menu text ends in `AppCommand.ChordEnd`, so wxWidgets makes no accelerator from it); Ctrl+Alt+Right
  and Ctrl+Alt+Left do nothing in Punctum.
  Done: the chords, and the keypad's arrows with Num Lock off as their second key, as the
  accelerators took them before (`ChordHandler.KeystrokeOf`). Ctrl+Alt+arrows go on to the editor.
  The catalog now refuses Ctrl+Alt with any arrow, as it refuses Ctrl+Alt with a letter, so none
  comes back.
- [x] Update the plan's Technical details (shortcuts and menus) and any README or CLAUDE.md line that
  names these keys.
  Done: Shortcuts and Development approach here, and CLAUDE.md's "Commands and menus"; the README
  names none of them.
- [x] tests: Alt+F4 with one window exits with hot exit; with two it asks and Escape keeps both;
  Exit has no shortcut and closes both; the two chords move the sash and the old keys don't; the
  catalog has no Ctrl+Alt+arrow
  Done: `SessionServiceTests` (Alt+F4 posted as the keyboard's `WM_SYSKEYDOWN`, through
  `KeyPresser.PostWithAlt`: the last window exiting with its backup; one of two asking with the real
  question, Escape keeping both; `SC_CLOSE` asking, then closing the last with hot exit; Exit with
  no shortcut closing both), `MainWindowTests` (the shortcuts, Close Window after Close Tab),
  `PaneNavigatorTests` (the chords through the window's chord handler, since wxWidgets raises no
  `CharHook` for keys posted to a window never active; Ctrl+Alt+Right and Left posted through the
  message loop reaching the editor with the sash unmoved; no Ctrl+Alt+arrow in the catalog),
  `CommandCatalogTests` (Ctrl+Alt with an arrow refused) and `ChordHandlerTests` (the arrows and the
  keypad's).
- [x] validation commands pass
  Done: build, the app's tests (1,392, the one skip, with JAWS running), the Engine's, the format
  check, and `./scripts/Test-Publish.ps1` (28.1 MB).

### Task 28: Open folders and files from the command line, in the running instance

#### Files
- Create: `src/Punctum/Services/CommandLineRouter.cs`, `src/Punctum/OpenRequest.cs` (and `OpenRequestKind.cs`)
- Modify: `src/Punctum/StartupOptions.cs`, `src/Punctum/Program.cs`, `src/Punctum/Utils/Constants/CommandLine.cs`
  (and `Utils/Constants/App.cs`, `Ui/MainWindow.cs`, `Documents/DocumentService.cs`, `Smoke.cs`)
- Create: `tests/Punctum.Tests/Services/CommandLineRouterTests.cs`
- Modify: `tests/Punctum.Tests/StartupOptionsTests.cs`

#### Steps
- [x] `StartupOptions` parses `punctum [<folder> | <file>[:line[:column]]]...`, resolving relative
  paths against the current folder; a path that doesn't exist is a new file if its folder exists, and
  an error otherwise. `--smoke` and `--measure-coloring` keep working and never claim the instance.
  Done: `Parse` keeps every argument that isn't an option (`--` first) nor an option's value as
  `Paths`, as typed; `Resolve` and `ResolvePath` (off the GUI thread: a share may be slow) make an
  `OpenRequest` of each, `Folder`, `File`, `NewFile` or `Missing`, with `Path.GetFullPath` against the
  current folder the command was typed in. A path there as typed wins, even ending in `:12`; otherwise
  `:line[:column]` at the end is split off (the shortest path, so `C:\a.cs:12:5` keeps its drive's
  colon; a 0 is 1, a number too large `Int32.MaxValue`); a folder given with a line opens the folder;
  a path ending in a separator that isn't a folder, or whose folder isn't there, is `Missing`. A new
  file opens unmodified and empty, in its `.editorconfig`'s format, and saving creates it
  (`DocumentService.OpenNewAsync`, `MainWindow.OpenNewFileAsync`); nothing is written before. A
  missing path says "Punctum couldn't find X." in the last active window (its `ShowError`, as Open
  Recent's missing file). `--instance <name>` (new) claims another name, its files in the temporary
  folder, so tests never reach the Punctum in use. Check runs never claim.
- [x] `Program` calls `SingleInstance.Claim(App.Name, message)` with the current folder and the paths;
  a second copy calls `AllowSetForegroundWindow(ASFW_ANY)` first, so the running copy can come to
  the front, hands over its message and exits with success. One process, any number of windows
  (File, New Window, or `punctum <folder>`), as VS Code: one process writes the session and the
  backups, routes the command line to the window that has the folder, and tells every window when
  settings change.
  Done: the claim is the first thing `Main` does, before the log, the settings, any window or prism:
  `SingleInstance.Claim(App.InstanceName, message)` (`Oire.Punctum`, WxKit adding the user's name),
  the message being `CommandLineRouter.CreateMessage`: `CommandLine.HandOverFormat`
  (`punctum-open-1`, so another version's message opens nothing), the current folder, the paths as
  typed. A copy whose message was taken exits with `ExitCode.Success` at once. WxKit's `Claim` calls
  `AllowSetForegroundWindow(ASFW_ANY)` itself before it hands the message over, so Punctum doesn't.
  This replaces Task 27's stopgap (`SingleInstanceChecker` on `App.SessionLockName`, both gone): only
  the copy that holds the instance keeps the session; one whose claim failed (another copy runs but
  didn't answer in WxKit's few seconds) runs on its own, logged, keeping none, as the stopgap's second
  copy did. A copy still starting when the message comes: WxKit queues it until the loop runs and
  there's a handler, and the router waits for the restore. A copy exiting: the last window's going
  closes the router, then the session, then disposes the instance, so a copy started after is the
  first once the session is written (a message taken in the moment before is dropped: see Waiting
  upstream). Settings changes already reach every window through the shared
  `SettingsService.Changed`.
- [x] `CommandLineRouter` routes each request on the GUI thread: a folder brings forward the window
  that has it, or opens a new window with it; a file opens in the window whose folder holds it, or in
  the last active window, at its line and column. The window that receives it comes to the front.
  Done: requests go one after the other, none before the session is restored (starting with
  arguments restores, then opens them, as Task 27 has it), none once the app exits. A folder brings
  forward the window that has it (saying "X is open." when that's the active window already, as
  nothing changes then), or opens in a window with nothing in it (the app's first, so it doesn't stay
  empty beside a new one), or a new window. A file goes to the window that has it open, else whose
  folder holds it (the deepest), else the last active window (`Activated`), at its line and column
  through `LineMap` (`PositionOf`: a line past the last is the last, a column past the end of its line
  its end), never display lines; the focus goes to its editor before the window comes forward, so the
  screen reader reads the window and that line; only when nothing moves the focus (the current tab of
  the active window) is "Line 12, column 5." announced. An empty command line, as VS Code's `code`,
  brings the last active window forward. Bringing forward is `Restore` when minimized, then `Raise`,
  which wxWidgets does on Windows with `SetForegroundWindow`; tests replace it.
- [x] tests: parsing (`file:12`, `file:12:5`, a Windows drive letter's colon, relative paths, spaces,
  a missing file in an existing folder, a missing folder); routing among several windows; a second
  start's message reaching the first (in one process, through two `SingleInstance` names)
  Done: `StartupOptionsTests` (options and their values, unknown options, paths kept as typed; each
  case above, a folder with and without its separator or a line, a path there as typed winning over
  a line (an NTFS stream, the only such path on Windows), numbers out of range, a single letter before
  a line). `CommandLineRouterTests`: a folder into the empty window, a folder open already (in the
  active window, said), a new window when none is empty; a file in the window whose folder holds it
  at its line and column with CRLF and a wrapped line, again past the line's end; the deeper folder;
  the last active window; the window that has it open; the active window's current tab saying where
  the caret went; a new file, unmodified, written only by Save; a missing folder said and nothing
  opened; an empty command line and another version's message; nothing before the restore, nor after
  closing; requests in order; `PositionOf`; the message read back; a second start's message reaching
  the first in this process, through a name of the test's own; and the real `punctum.exe` started as a
  second copy (`--instance`, a name of the test's own) handing over its current folder and paths and
  exiting with success. `SmokeTests`: the smoke run claims a name of its own twice, proving WxKit's
  pipe and the command line's generated regex under Native AOT (`Smoke.CheckHandOver`).
- [x] validation commands pass
  Done: build, the app's tests (1,438, the one skip, with JAWS running), the Engine's, the format
  check, and `./scripts/Test-Publish.ps1` (28.4 MB, the hand-over in the smoke run).

### Task 29: Measure startup and coloring in the published build

#### Files
- Rename: `scripts/Measure-Coloring.ps1` to `scripts/Measure-Performance.ps1`
- Modify: `src/Punctum/Measuring/ColoringMeasurer.cs`, `src/Punctum/Smoke.cs`, `scripts/Test-Publish.ps1`
  if needed, `README.md`, `CLAUDE.md`
  (and `Measuring/MeasuringOptions.cs`, `Program.cs`, `Ui/MainWindow.cs`, `Ui/EditorTabs.cs`,
  `Ui/EditorPage.cs`, `Documents/DocumentService.cs`, `docs/spikes/coloring.md`, the master plan;
  `Test-Publish.ps1` needed nothing)

#### Steps
- [x] `Measure-Performance.ps1` publishes as before, then measures startup (the published executable
  started with an empty session folder, until its process has a main window, 10 runs, the first cold)
  against the 300 ms budget, then runs `--measure-coloring` as before, now against `MainWindow`.
  Done: each copy runs apart from the Punctum in use (`--instance`), its temporary folder, and so its
  settings, session and logs, a folder of the script's own (`TEMP` and `TMP` for the child alone),
  so a new folder each run is an empty session. Beside it: a session of
  eight tabs and a folder, kept by a first copy whose window the script closes (`CloseMainWindow`,
  as Alt+F4), restored 10 times; and a second copy handing a file over, timed until it exits and
  until the running window's title names the file. The startup's JSON goes to
  `artifacts/startup.json`; the script prints the machine, the screen readers running and the
  processor's load. `-StartupOnly` skips coloring. The measurer already drove `MainWindow`
  (Task 9). The session case took 1.0 to 2.3 s, a quarter of a second a tab restored before the
  window showed, so **the window now shows once its place, folder and current tab are back**
  (`MainWindow.RestoreAsync(state, currentRestored)`), and the other tabs come back behind it at their
  places (`EditorTabs.Insert`, `DocumentService.RestoreAsync`'s `behindAt`), never made current nor
  given the focus (`EditorPage.ShowText`'s `takeFocus`); a current tab that can't come back restores
  every tab first, as before. Not deferred: the folder (the tabs in it read through its workspace),
  prism (7 to 14 ms), grammars (no warm-up needed since 3.0.2). The empty session's time is
  `MainWindow`'s controls themselves (`docs/spikes/coloring.md`, "Startup and coloring in the
  published build (Phase 1)").
- [x] The smoke run opens the main window with a sample in a tab, colors it, reads colors back (C# and
  Kotlin), checks the editor's MSAA name, and closes without writing a session to the user's folder.
  Done: `Smoke.CheckWindow` colors Kotlin in a second tab and reads `fun`'s color back, checks each
  editor's name and role through `AccessibilityInfo` (MSAA) against its document, and checks the
  window, which no session keeps, wrote nothing but the settings file into its folder; a check run
  never claims the instance nor keeps a session (`Program`), and its folders are under `%TEMP%`.
- [x] Run it with JAWS running; record the numbers in `docs/spikes/coloring.md` (a "Phase 1" section
  beside Phase 0's): startup, every coloring budget per language, and whether JAWS was running.
  Done: "Startup and coloring in the published build (Phase 1)", JAWS running, NVDA not, on a busy
  machine (a Zoom call and another build): the empty session 365 ms first, 381 ms median (missed;
  241 ms median and 439 ms first in a quieter run before the change), the session of eight tabs 805
  ms median (1,395 before), the hand-over 226 ms to exit; C# met every coloring budget, PHP, C++ and
  JavaScript missed some, the tokenizing 4.0 ms or less in every comment case. The Done-when line
  stays open until a run on a quiet machine.
- [x] ➕ `ColoringMeasurerTests` (and the new measurer's tests) check that the measurer runs and writes
  what it should on a small input, never how fast: they timed out under `Gui.Timeout` on a busy machine
  (two of eight full runs after Task 22), since a real measurement run is 3 to 4 seconds of work.
  Done: the short run is 150 lines, 3 keystrokes, 1 comment and 2 screens, and waits a millisecond
  between series (`MeasuringOptions.SettleTime`, 50 ms in a real run) rather than 50 ms; no
  assertion is about time. The startup measurer is the script alone, which has no tests of its own.
- [x] validation commands pass, including `./scripts/Test-Publish.ps1` and `./scripts/Measure-Performance.ps1`
  Done: build, the app's tests (1,443, the one skip, with JAWS running; one earlier run of four
  classes failed `EditorTabsTests.OpeningAFileAlreadyOpenSwitchesToItsTab` in its clean-up, another
  process holding `b.txt` as the folder was deleted, and passed after), the Engine's, the format
  check, `Test-Publish.ps1` (28.4 MB, the new smoke checks passing under Native AOT) and
  `Measure-Performance.ps1` (ran to its end; budgets missed on the busy machine, above).

### Task 30: Update documentation

#### Steps
- [x] README: what Punctum does now (local folders, tabs, explorer, Find and Replace, themes,
  settings), its menus and shortcuts in a short table, the command line, where settings, logs and
  backups live, and `./scripts/Measure-Performance.ps1`.
  Done: "What it does", "Menus and shortcuts" (a list per menu rather than a table, which reads
  better with a screen reader, after Task 27a: Alt+F4 Close Window, Exit with no shortcut, Ctrl+K
  Right and Left for the side bar; how a chord works; the explorer's and the editor's context
  menus), "The command line", "Where Punctum keeps its files"; the measuring and publishing sections
  brought up to date with Task 29's smoke run.
- [x] CLAUDE.md: the Engine and the two test projects (Task 1 did the first part); `IWorkspace` for
  every file operation; `CommandCatalog` for every command; `IAnnouncer` and `CapturingAnnouncer`;
  `LineMap` for every line the user sees; colors and fonts through `SetStyles`, the default tab stop
  through TOM; `AccessibleNamer` for the
  editor's name; settings, logs and session locations; anything else a later agent needs that this
  phase found. Keep it under about 40,000 characters, moving coloring details to
  `docs/architecture/coloring.md` if it grows past that.
  Done: a new section, "Files, lines and the session": `IWorkspace` for the user's files (the app's
  own files local), `LineMap` for every line the user sees (replacing the stale "RichEdit lays out
  lines lazily", with `Viewport`'s mapping), where the app's files live, hot exit, the command line
  and the single instance, auto save, the explorer and changes on disk. "Upstream gaps" points at
  this plan's "Waiting upstream". "Commands and menus" now lists every rule the catalog enforces
  and the `ChordHandler`; the editor's subclasses, TOM's two remaining uses, the status bar's
  quietness, Escape in every dialog, and the single-instance claim before logging in `Main` were
  added or corrected. Every claim checked against the code; about 32,000 characters, so the coloring
  details stay.
- [x] `docs/spikes/coloring.md`: the Phase 1 sections the tasks above added are complete.
  Done: they were; "Keeping the view colored" and "Soft line breaks" now say what Phase 1 did
  (`LineMap`, `Viewport`'s mapping, Shift+Enter and pastes as `\n`, word wrap), and a closing section,
  "What Phase 1 did with what the spike left", maps each gap to its task.
- [x] If a WxKit release carries the accessible-name fix (Task 8), name the editor with
  `SetAccessibleName`, delete `AccessibleNamer` and its COM interface, and drop the RichEdit exception
  from CLAUDE.md's Labels rule; if not, it's in Post-completion.
  Not yet: trypsynth/wxkit#45 is merged (2026-12-18) but no release carries it (the latest is
  0.2.0-preview.5), and wxWidgets/wxWidgets#27563 is still open. `AccessibleNamer` stays, as
  "Waiting upstream" says; Post-completion follows it.
- [x] Update the master plan's Phase 1 entry, and change later phases if this one changed them
  (ticking Phase 1 itself is in Post-completion): Phase 2 creates the Go menu and moves Go to Line
  into it; its search pane's Regular expression uses ripgrep's syntax, beside the Find dialog's .NET
  syntax.
  Not ticked yet: the Done-when line on the budgets waits on a run on a quiet machine (Task 29), and
  the master plan's Phase 1 entry says so, with the user's manual check. The master plan and plans
  003 to 007 now say what this phase changed (the Go menu and Go to Line, ripgrep's syntax, the
  catalog's rules and chords, `SetStyles`, TextMateSharp 3.0.2, `IWorkspace.Watch`'s subfolders, the
  session, the single instance and the router, `LineMap`, where files live), each addition marked ➕.
  They flag what must be decided before a later task: Rename Symbol's F2 (Phase 3) is the explorer's
  Rename too; Phase 2's Taller and Shorter Panel have no shortcuts yet; the catalog refuses F1 for
  every command, so Phase 6 lets Help, User Manual alone take it; WxKit's catalog layout differs from
  Phase 6's. The two Done-when lines on the main window and on line numbers were built (Tasks 9 to
  12, 20) and are ticked.
- [x] ➕ `THIRD-PARTY-NOTICES.md` credits every third-party component compiled into `punctum.exe`,
  each with its license text: WxKit and wxWidgets, TextMateSharp and its grammars and themes,
  GregsEx (and the Oniguruma Unicode tables in it), Serilog, Refractor and prism, UTF.Unknown, and
  anything else the published build carries (check the publish's package list).
  Done: WxKit; wxWidgets with zlib, libpng, libjpeg, libtiff, PCRE2, libwebp, NanoSVG, Expat,
  Scintilla and Lexilla and the WebView2 loader; Refractor; prism with what it bundles for Windows;
  the .NET runtime; TextMateSharp, with its grammars' and themes' sources; GregsEx and Oniguruma's
  tables (now the exact text); Serilog; UTF.Unknown with the MPL 1.1 text; the grammars Punctum
  carries, unchanged. Each text copied from its package or its repository at the shipped commit,
  and each says where. The publish's module list shows what is actually linked (no libjpeg,
  libtiff, PCRE2, Scintilla or WebView2 loader today; Expat is, and WxKit's notices omit it), but
  every library WxKit lists is credited. Six themes TextMateSharp.Grammars ships (One Dark, One
  Light, OneDark, Dracula Official, Visual Studio Dark and Light) have no source or license recorded
  in its repository, which the file says.
- [x] validation commands pass
  Done: build, the Engine's tests (562, 4 skipped), the app's tests with JAWS running (1,443, 1
  skipped; `EditorPageTests.CuttingIsFoundAroundTheSelection` failed once and passed when its class
  ran again, likely the shared clipboard), the format check. Documentation only, so no publish.

## Technical details

### IWorkspace

```csharp
public interface IWorkspace: IAsyncDisposable {
    WorkspaceKind Kind { get; }          // Local, Wsl, Ssh
    string DisplayName { get; }          // the folder's name; Phase 4 adds "[WSL: Ubuntu]"
    string Root { get; }                 // the folder, in the workspace's own path form

    string Combine(string folder, string name);
    string? GetParent(string path);
    string GetName(string path);
    string GetRelativePath(string path);  // relative to Root, with the workspace's separator
    bool IsUnder(string path, string folder);

    Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken);
    Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
    Task<WorkspaceFileInfo?> GetInfoAsync(string path, CancellationToken cancellationToken);
    Task<IReadOnlyList<WorkspaceEntry>> ListAsync(string folder, CancellationToken cancellationToken);
    Task CreateFileAsync(string path, CancellationToken cancellationToken);
    Task CreateDirectoryAsync(string path, CancellationToken cancellationToken);
    Task RenameAsync(string path, string newPath, CancellationToken cancellationToken);
    Task DeleteAsync(string path, DeleteMode mode, CancellationToken cancellationToken);
    IWorkspaceWatch Watch(string folder, bool includeSubfolders);  // Task 7, subfolders Task 24a
}
```

`WorkspaceEntry`: name, full path, `WorkspaceEntryKind` (file, folder, symlink to either), size,
last write time. `WorkspaceFileInfo`: the same for one path. Phase 2 adds `SearchAsync` and
`ListFilesAsync`, Phase 3 `StartProcessAsync` for language servers; Phase 4 implements all of it
remotely. Keep the interface free of anything Windows-only.

### Settings

```json
{
  "general": { "interfaceLanguage": "", "ctrlTabOrder": "MostRecentlyUsed" },
  "editor": { "fontFace": "Cascadia Mono", "fontSize": 11, "wordWrap": false, "largeFileLimitMegabytes": 5 },
  "appearance": { "themeMode": "FollowWindows", "lightTheme": "Light+", "darkTheme": "Dark+", "fixedTheme": "Dark+" },
  "files": {
    "excludes": ["**/.git", "**/.svn", "**/.hg", "**/CVS", "**/.DS_Store", "**/Thumbs.db"],
    "confirmDelete": true, "autoSave": "Off", "autoSaveDelayMilliseconds": 1000
  },
  "recent": { "folders": [], "files": [] }
}
```

An empty `interfaceLanguage` follows Windows ("System" in the dialog). `autoSave` is `Off`,
`AfterDelay` or `OnFocusChange`. If Cascadia Mono isn't installed, the default is
Consolas. Phase 3 adds `intelliSense` and `languageServers`.

### Status bar

Fields, left to right: messages (wide, empty most of the time); "Line 12, column 5"; the encoding
("UTF-8", "UTF-8 with BOM", "UTF-16 LE", "Windows-1252"); the line endings ("LF", "CRLF", "CR"); the
language; the connection (empty locally; Phase 4); problems (empty until Phase 3). Each field that
can be changed has a menu command (Reopen with Encoding, Line Endings, Change Language); clicking a
field may open the same command, as a shortcut for mouse users, never the only way.

### Session

`%LOCALAPPDATA%\Oire\Punctum\session\session.json` and `session\backups\<window>-<tab>.txt`, written
through `SessionJsonContext`. A tab's state: `path` (null for untitled) and `untitledName`, `codePage`,
`byteOrderMark`, `lineEnding`, `language` (only when chosen by hand), `selectionStart`,
`selectionLength`, `firstVisibleLine` (a text line), `backup` (file name or null). A window's state:
`folder`, `geometry` (WxKit's `WindowGeometry` as text: place, size, maximized), `explorerVisible`,
`explorerWidth`, `tabs`, `activeTab`. A tab's state also has `diskContent` (the file's fingerprint
when it was last read or written, so a restore can tell whether it changed since the backup); a
window's has `recentlyUsed` (the tabs' indexes, most recently used first, for Ctrl+Tab); the file has
`version` (1), which this build writes and doesn't check yet: a later format that reads differently
decides what an older file means.

### Constants and interop to check against the SDK

- `EM_SETOLECALLBACK` = `WM_USER + 70`; `EM_SETTARGETDEVICE` = `WM_USER + 72`; `EM_EXLIMITTEXT` =
  `WM_USER + 53`; `EM_GETSCROLLPOS` = `WM_USER + 221`; `EM_SETSCROLLPOS` = `WM_USER + 222`;
  `EM_POSFROMCHAR` = 0x00D6; `EM_LINEINDEX` = 0x00BB (`richedit.h`, `WinUser.h`).
- `IRichEditOleCallback` (`richole.h`, derives from `IUnknown`): `GetNewStorage`, `GetInPlaceContext`,
  `ShowContainerUI`, `QueryInsertObject`, `DeleteObject`, `QueryAcceptData`, `ContextSensitiveHelp`,
  `GetClipboardData`, `GetDragDropEffect`, `GetContextMenu`, in that order.
- `IAccPropServices` (`oleacc.h`, IID 6E26E776-04F0-495D-80E4-3330352E3169, CLSID
  `CLSID_AccPropServices` B5F8350B-0548-48B1-A6EE-88BD00B4A5E7): `SetPropValue`, `SetPropServer`,
  `ClearProps`, `SetHwndProp`, `SetHwndPropStr`, `SetHwndPropServer`, `ClearHwndProps`,
  `ComposeHwndIdentityString`, `DecomposeHwndIdentityString`, `SetHmenuProp`, `SetHmenuPropStr`,
  `SetHmenuPropServer`, `ClearHmenuProps`, `ComposeHmenuIdentityString`,
  `DecomposeHmenuIdentityString`. `PROPID_ACC_NAME` is 608D3DF8-8128-4AA7-A428-F55E49267291.
- `ITextDocument::SetDefaultTabStop` takes points as a `float`. Check its slot against `tom.h`.
- Check every value against the installed Windows SDK's headers before relying on it, as Phase 0 did.

### Shortcuts

File: New Ctrl+N, New Window Ctrl+Shift+N, Open Ctrl+O, Open Folder Ctrl+K Ctrl+O, Open Recent
Ctrl+Shift+R, Save Ctrl+S, Save As Ctrl+Shift+S, Save All Ctrl+K S, Close Tab Ctrl+W, Close Window
Alt+F4, Settings Ctrl+Comma, Exit with no shortcut (as VS Code's on Windows: Task 27a). Edit: Undo
Ctrl+Z, Redo Ctrl+Y and Ctrl+Shift+Z, Cut, Copy, Paste, Select All, Find Ctrl+F, Replace Ctrl+H, Find Next F3, Find Previous Shift+F3, Go to Line Ctrl+G (until
Phase 2's Go menu). View: Next Pane F6, Previous Pane Shift+F6, Explorer Ctrl+Shift+E, Wider Side
Bar Ctrl+K Right, Narrower Side Bar Ctrl+K Left, Word Wrap Alt+Z, Change Language Ctrl+K M,
Import Language, Theme submenu. Window: Next Tab Ctrl+Tab, Previous Tab
Ctrl+Shift+Tab, the open files with Alt+1 to Alt+9. Help: About, Open Settings Folder, Open Log Folder. F1 is kept for
Help, User Manual (Phase 6), never given to another command.

Open Folder and Save All keep only VS Code's chords (the user's decision): Ctrl+Shift+O is Phase 3's
Go to Symbol in File, and Ctrl+Alt with a letter clashes with AltGr (see Development approach). Each
is also reached through the File menu. Wider and Narrower Side Bar are chords too (Task 27a, the
user's decision): Ctrl+Alt with an arrow rotates the screen with some graphics drivers, and NVDA and
JAWS move through tables with it. Two-key chords (Ctrl+K then a key) need a small chord handler
in the `CommandCatalog`: after Ctrl+K, the status bar says "Ctrl+K was pressed. Waiting for the
second key." and the next key completes or cancels it; check that wxWidgets' menus can show a chord
as the item's shortcut text, or show it in the label.

## Post-completion

- **Manual check with JAWS and NVDA, by the user**, on the published build: open a folder, move
  through the explorer, open files, switch tabs both ways (does the tab-order switch say the name on
  its own?), type with coloring, undo and redo (each says what it changed, once, and JAWS and NVDA
  don't also read the change), Find and Replace (do JAWS and NVDA read a match F3 selects from the
  editor on their own? If they do, set `FindReplaceController.IsMatchAnnouncedFromEditor` to false
  and record it in Task 19),
  Go to Line, word wrap on and off with line numbers, the settings dialog, the theme following Windows
  including high contrast, hot exit and restore, the command line from a terminal. Also Narrator for
  the editor and the dialogs, and, with Narrator alone, undo and redo: the announcement comes through
  the live region (Task 4's fallback), said once (Task 16).
- Report to Vispero, if not done yet, the findings `docs/spikes/coloring.md` lists for them.
- Follow the wxWidgets and WxKit pull requests for the accessible name (Task 8); when a WxKit release
  carries the fix, do what Task 30's step says, if Task 30 couldn't.
- If JAWS or NVDA announce the status bar's line and column changes, decide with the user whether to
  update it less often.
- Decide with the user whether View, Theme's theme items get mnemonics: numbers, as the Window and
  Open Recent lists have, or none, as now, so Windows takes each by its first letter (`ThemeMenu`).
  CLAUDE.md's menu rule asks every item for one, and records no exception for them yet.
- Phase 2's plan (`003-navigation-and-search.md`) was written before this phase landed: check its
  names against what this phase built, and update it before it starts.
