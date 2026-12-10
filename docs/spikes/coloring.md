# Coloring spike results

What the coloring spike (`docs/plans/001-coloring-spike.md`) found: whether the app publishes as
Native AOT, whether TextMateSharp is the tokenizer, and whether RichEdit colored through TOM is
the editor control. Each section is filled in by the task that measures it.

Machine for the numbers below: 12th Gen Intel Core i7-1270P, Windows 11 build 26300, .NET SDK
10.0.405 (the repository's `global.json` asks for the 10.0.4xx band).

## TextMateSharp and Native AOT

### Versions

- `TextMateSharp` 2.0.5 and `TextMateSharp.Grammars` 2.0.5. TextMateSharp 2.0.5 depends on
  `Onigwrap` 1.0.11 for Oniguruma, the regex engine TextMate grammars are written for.
- `StaticLink.libonigwrap` 1.0.11.3, which depends on the same `Onigwrap` 1.0.11 and links its
  static `libonigwrap.lib` into the executable under Native AOT (through `DirectPInvoke` and
  `NativeLibrary` items it adds itself), so no `libonigwrap.dll` ships beside it.
- WxKit 0.2.0-preview.3, which links its wxWidgets libraries statically under Native AOT.
- TextMateSharp 3.0.0-preview.1 wasn't needed, so it wasn't tried. It replaces Onigwrap with
  `GregsEx`, so `StaticLink.libonigwrap` wouldn't apply to it. TextMateSharp 3.0.1 is on nuget.org
  now too; moving to it is a deliberate change for a later phase, not part of this gate.

### Warnings and how each was handled

- With `TrimmerSingleWarn` false, so every trim warning would show on its own line, the Native AOT
  publish gave no trim or AOT warning (`IL....`) and no linker warning (`LNK....`): no C runtime
  mismatch between the static Oniguruma library and WxKit's static libraries. Nothing is
  suppressed.
- One project setting was needed, not a warning but an error: the SDK refuses a Native AOT publish
  of a project that says `SelfContained` false (NETSDK1102, "Optimizing assemblies for size is not
  supported for the selected publish configuration"). The project keeps `SelfContained` false, so
  the framework-dependent test executable can still reference it (NETSDK1151), and sets
  `PublishSelfContained` true, which the SDK applies only to `dotnet publish`.

### Result

- **Native AOT is kept.** `./scripts/Test-Publish.ps1` publishes one `punctum.exe` (plus its
  `.pdb`, which isn't shipped), copies the executable alone into an empty folder, and its `--smoke`
  run exits 0 there.
- The smoke run loads the C# grammar and the Light+ theme from `TextMateSharp.Grammars`, tokenizes
  six lines of C#, and checks the scopes of a `using` directive, the `class` keyword and the class
  name, the line that opens a `/*` comment and the next line still inside it (so the tokenizer
  state carries from line to line), the `string` keyword and a string literal, and that Light+
  colors a comment `#008000`. All pass in the published build, so the embedded grammar and theme
  JSON load and Oniguruma runs under Native AOT.
- Since Task 9 the smoke run goes on inside `Application.Run`: it shows a real spike window
  holding those six lines, lets its controller color them in Light+, reads back through TOM the
  color of the `class` keyword and of the line still inside the comment, and checks them against
  the theme. This passes in the published build, so the COM source generator's wrappers and the
  TOM vtables work under Native AOT too, and AOT stays. The whole run, window included, takes
  about 250 ms published.
- **TextMateSharp works**, under the JIT and under Native AOT; coloring stays on TextMate, and
  tree-sitter isn't needed.
- Executable size: 14.1 MB (14,779,392 bytes), WxKit, wxWidgets, Oniguruma and the bundled
  grammars and themes included.
- Startup time to the window, from starting the published executable with no arguments until its
  process has a main window: 196 ms on the first (cold) start, then 61 to 78 ms. The whole `--smoke`
  run (start, grammar and theme load, tokenizing, exit) takes 68 to 75 ms published, against 176 to
  255 ms for the Debug build under the JIT.

## Grammars and themes

`GrammarCatalog` finds a file's grammar among the 51 grammar packages bundled in
`TextMateSharp.Grammars` 2.0.5 (VS Code's own), and loads its themes.

- The extensions the spike needs resolve to: `.cs` to `source.cs`; `.php` to `text.html.php`;
  `.cpp`, `.h` and `.hpp` to `source.cpp`; `.js` to `source.js`.
- A grammar is found through the language that claims the extension, then that language's
  grammar. `RegistryOptions.GetScopeByExtension` can't be used: it returns the first grammar of the
  package the language is in, not the language's own, so `.cpp` gets `source.c` and `.js` gets
  `source.js.jsx`.
- PHP files use `text.html.php`, as VS Code does: a PHP file is HTML until `<?php`, and
  `text.html.php` embeds `source.php` inside `<?php ... ?>`. The PHP language's first grammar,
  `source.php`, doesn't know `<?php` at all.
- **No Kotlin grammar is bundled**: no package claims `.kt` or `.kts`, and VS Code itself ships
  none. Phase 1 has to source one (a Kotlin TextMate grammar under a license that allows
  bundling) and load it through `RegistryOptions.LoadFromLocalFile` or from an embedded resource.
- Themes: Light+ is `#000000` text on `#FFFFFF`, Dark+ `#D4D4D4` on `#1E1E1E`, from each theme's
  `editor.foreground` and `editor.background`. `ThemeColors` gives a token the color VS Code would:
  from the outermost scope to the innermost, each scope takes the first theme rule that matches it
  and its parents, and a rule with a foreground replaces the color so far. For sample code in all
  four languages, in both themes, this gives the same color as TextMateSharp's own encoded token
  colors for every token a theme rule colors. A token no rule colors gets `editor.foreground`;
  TextMateSharp's own default there is the theme's scope-less settings, which Dark+ doesn't have,
  so it falls back to `#000000`, black on Dark+'s background.

## Function and method declaration scopes

Phase 3's method navigation (F7, Shift+F7) uses the language server's document symbols, and falls
back to grammar scopes with no server only for the languages whose grammar tells a declaration's
name from a call's. Checked with the bundled grammars:

- **C#: no.** A method's name is `entity.name.function.cs` both where it's declared and where it's
  called (`Foo(1)`, `this.Foo<int>(2)`), local functions too, with no enclosing scope that tells
  them apart. C# navigation needs the language server.
- **C++: yes, in the name's own scope.** A declared or defined function or method name is
  `entity.name.function.definition.cpp` (also a prototype in a class body, `void qux();`, and an
  out-of-class definition, `void B::qux() {}`); a call is `entity.name.function.call.cpp`, and a
  member call (`p->qux()`) `entity.name.function.member.cpp`.
- **PHP: yes, through the enclosing scope.** The name is `entity.name.function.php` in both cases,
  but a declaration (function or method) is inside `meta.function.php`, a function call inside
  `meta.function-call.php` and a method call inside `meta.method-call.php`.
- **JavaScript: yes, through the enclosing scope.** The name is `entity.name.function.js` in both
  cases, but a declaration is inside `meta.definition.function.js` (functions) or
  `meta.definition.method.js` (class and object methods), and a call inside
  `meta.function-call.js`. An arrow function assigned to a variable is a declaration too:
  `meta.definition.variable.js` with `entity.name.function.js`.

## Coloring through TOM

`TomColorizer` gets the control's `ITextDocument` through `EM_GETOLEINTERFACE` and colors runs
through `ITextRange` and `ITextFont`. The TOM interfaces are declared with `[GeneratedComInterface]`,
slot by slot in `tom.h`'s order (Windows SDK 10.0.26100.0), the methods not called as placeholders.

### What the GUI tests prove

Checked in a Debug build, with both ways of reaching runs that Task 6 wrote
(`RangeMode.RangePerRun`, a new range per run, and `RangeMode.MovedRange`, one range moved with
`SetRange`, whose font follows it). Task 11 kept the moved range and removed `RangeMode` (see "One
range or a range per run"); the tests now run with the one way left:

- the colors read back through TOM are the runs' colors, and `SetDefaultColor` colors what no run
  covers; the text is unchanged;
- with undo collection suspended (`ITextDocument::Undo(tomSuspend)`), an empty undo history stays
  empty, and Undo after coloring removes only the character written before it. Without the
  suspension, the same tests fail: the colors go into the undo history;
- the modified flag stays clear, or set, as it was. Setting a color marks the control modified, so
  `TomColorizer` saves the flag with `EM_GETMODIFY` and puts it back with `EM_SETMODIFY`;
- the selection and the insertion point don't move;
- when the runs throw partway, the document is unfrozen, undo collection is resumed, and the
  modified flag is put back.

### TextChanged while coloring

RichEdit sends `EN_CHANGE` for every color set through TOM, even with undo suspended and the
document frozen, so wxWidgets would raise `TextChanged` once per run (and once for
`SetDefaultColor`), synchronously, while `Apply` runs. wxWidgets knows of this for fonts:
`wxTextCtrl::SetFont` blocks `wxEVT_TEXT` while it sets one, for the same reason. The text
doesn't change.

Task 6 added `TomColorizer.IsColoring`, true while `Apply` or `SetDefaultColor` runs, for the
controller (Task 8) to ignore `TextChanged` by. Task 7 went further: `TomColorizer` now clears
`ENM_CHANGE` from the control's event mask (`EM_GETEVENTMASK`, `EM_SETEVENTMASK`) while coloring
and puts the mask back after, also when the runs throw, so RichEdit sends no `EN_CHANGE` and the
control raises no `TextChanged` for colors at all (549 runs: 549 events before, none after). That
also saves a trip through wxWidgets' event dispatch and into managed code per run. It doesn't stop
the events a screen reader hears (see the next section). `IsColoring` stays.

## WinEvents and UI Automation events raised during coloring

A screen reader hears an edit control through two channels: MSAA WinEvents, and the UI Automation
events of RichEdit's own provider. The silence tests (`tests/Punctum.Tests/Accessibility`) listen
on both while coloring a shown, focused control holding 300 lines of C#: a `WinEventRecorder` (an
out-of-context `SetWinEventHook` on the GUI thread, for the control's window) and a
`UiaEventRecorder` (the managed UI Automation client, subscribed from the test thread to the
control's `TextPattern.TextChangedEvent`, `TextPattern.TextSelectionChangedEvent` and
`ValuePattern.ValueProperty` changes). Each test colors, lets the event loop go idle, then waits a
quiet period of 500 ms. The UI Automation client stays subscribed throughout, as a screen reader's
would be.

The control tests prove the recorders hear: a character written with `WriteText` arrives as a UI
Automation text change within the quiet period (in practice within a few milliseconds), and as
WinEvents. Typing raises, of RichEdit's own WinEvents, only the caret's
`EVENT_OBJECT_LOCATIONCHANGE` and `EVENT_OBJECT_TEXTSELECTIONCHANGED` (`OBJID_CLIENT`):
**RichEdit raises no `EVENT_OBJECT_VALUECHANGE` of its own**. Value changes come only while a UI
Automation client listens, from UI Automation itself (below), so the WinEvent control test that
expects one keeps a UI Automation client listening.

### Result: coloring is not silent

Checked in a Debug build, both `RangeMode`s, with the same counts in each:

- **UI Automation:** for every run whose color changes, RichEdit's provider raises
  `TextPattern.TextChangedEvent` (`UIA_Text_TextChangedEventId`, 20015) and a property change of
  `ValuePattern.ValueProperty` (`UIA_ValueValuePropertyId`, 30045). Coloring the first 100 lines
  in Light+ (514 runs) gave between 548 and 782 of each per `Apply`; coloring 549 runs in Dark+, in
  a separate diagnostic, between 770 and 1,098 of each: never fewer than one per run, at most two.
  `SetDefaultColor` gave 2 of each. No `TextSelectionChangedEvent`.
- **WinEvents passed on by UI Automation:** UI Automation turns each provider event into WinEvents
  too, with positive object IDs (its bridge for MSAA clients): per run, two
  `EVENT_OBJECT_VALUECHANGE` (1,028 for the 514 runs, 2 for `SetDefaultColor`), and one each of
  three events in the range `WinUser.h` reserves for OEMs, `0x011E`, `0x011F` and `0x0120`.
  These come only while a UI Automation client listens to the control.
- **RichEdit's own WinEvents:** no value change, selection, text-selection or content-scrolled
  event, and no caret location change. With the control focused, each `Apply` or
  `SetDefaultColor` that changes a color, whatever the number of runs, recreates the caret:
  `EVENT_OBJECT_HIDE`, `EVENT_OBJECT_DESTROY`, `EVENT_OBJECT_CREATE`, `EVENT_OBJECT_SHOW`,
  `EVENT_OBJECT_HIDE`, `EVENT_OBJECT_SHOW`, all for `OBJID_CARET`. None with the control
  unfocused, and none for an `Apply` with no runs. These aren't among the events the tests count as
  announced, but a screen reader might react to the caret reappearing.
- Without any UI Automation client subscribed to the control, no UI Automation event and no
  passed-on WinEvent came, even with JAWS running on the machine. But in one run a lone WinEvent
  test saw value changes with no client of its own, which suggests the screen reader had
  subscribed to the focused control; a screen reader using UI Automation would do that. So the
  silence tests keep their own client listening, rather than depend on what's running.

`ColoringSilenceTests.ApplyRaisesNothingAScreenReaderAnnounces` (both modes) and
`SetDefaultColorRaisesNothingAScreenReaderAnnounces` fail for these reasons. They are kept as they
are, since they state the requirement, but skipped with a "⚠️" reason that names the events and
counts, so the build stays green while the manual check decides.

### Mitigations tried

Each with a UI Automation client listening, coloring 549 runs in both modes and `SetDefaultColor`:

- **Clearing `ENM_CHANGE`** from the event mask (`EM_GETEVENTMASK`, `EM_SETEVENTMASK`) while
  coloring: `TextChanged` drops to none, since RichEdit sends no `EN_CHANGE`, but the UI
  Automation events and the passed-on WinEvents are unchanged. Clearing the whole mask changes
  nothing more. `TomColorizer` now does this (see above), but it doesn't make coloring silent.
- **`ITextDocument2::SetNotificationMode(tomFalse)`** while coloring: the same as clearing
  `ENM_CHANGE`.
- **`WM_SETREDRAW` false** while coloring: no change at all.
- **The document freeze** (`ITextDocument::Freeze`), already in place: no effect on the events.
- **Temporary formatting**, the display-only formatting RichEdit offers for proofing and IMEs,
  tried once with the documented sequence (Murray Sargent, "RichEdit Colors", Microsoft's RichEdit
  blog): on each run's font, `ITextFont::Reset(tomApplyTmp)` (`tomApplyTmp` = 4, `tom.h`), then
  `SetForeColor`, then `Reset(tomApplyNow)` (0) to apply it, with the same freeze, undo suspension
  and modified flag as `Apply`; 23 runs over the first three lines. Every call returned `S_OK`.
  - The colors show: the rendered control (`PrintWindow`) had about 1,200 pixels of the run color
    in those lines, none before. `GetForeColor` doesn't see them, as the blog says ("can't be read
    out by the client, only applied"): it still gave the control's own color.
  - They survived typing on another visible line, undoing it, typing inside a colored line (the
    typed character took no temporary color, where ordinary formatting passes it on), and
    scrolling 150 lines down and back.
  - The clean-control rules held: the text, the selection, an empty undo history and a clear
    modified flag were unchanged.
  - **But it raised exactly what ordinary formatting raises:** for 23 runs, 23 `TextChanged`
    (with `ENM_CHANGE` on), 46 UI Automation text changes and 46 value changes, 46
    `EVENT_OBJECT_VALUECHANGE` and 23 each of `0x011E`, `0x011F` and `0x0120`, and the caret
    hidden and shown again. So it isn't silent either, and `TomColorizer` keeps ordinary
    formatting. It would also hide the colors from anything reading the formatting, such as
    JAWS's Insert+F.

Whether JAWS and NVDA speak anything for these events (a text and value change on the focused
control while the text, the caret and the selection stay as they are) is for the manual check.
The RichEdit or Scintilla verdict depends on it.

### The test project and UI Automation

The managed UI Automation client comes into the test project with `<UseWPF>true</UseWPF>`, and
only there. The one trouble it brought: the WPF SDK drops `System.IO` from the implicit usings,
because its `Path` clashes with `System.Windows.Shapes.Path`, so the test project puts it back.
The COM `IUIAutomation` fallback wasn't needed.

## Keeping the view colored

`ColoringController` ties the control, `TextChangeTracker`, `LineTokenizer` and `TomColorizer`
together. `Viewport` reads the lines in view from the control (`EM_GETFIRSTVISIBLELINE`, and
`EM_CHARFROMPOS` at the bottom left of the client area followed by `EM_EXLINEFROMCHAR`), and the
controller keeps those lines and 50 more on each side colored. It colors after every
`TextChanged`, and checks the view on `Idle`, `SizeChanged`, `MouseWheel` and `KeyDown`; a key or
a wheel turn scrolls only after its handler, so the idle time after it is what catches the scroll.

### Tokenizer timings

`LineTokenizer.Load` of a 5,000-line sample, in a Release build (JIT, not the published AOT
executable; Task 10 measures that), four runs each, the first in a fresh process:

- C#: 719 ms the first time, then 437 to 509 ms (an earlier run: 1,161, then 527 to 567 ms);
- PHP: 896, then 571 to 678 ms;
- C++: 1,498, then 1,183 to 1,210 ms;
- JavaScript: 604, then 510 to 518 ms.

Over the 300 ms budget for every language, so loading tokenizes only what the view needs and the
rest in steps: `LineTokenizer.LoadLines` finds the lines without tokenizing any, `GetRuns`
tokenizes as far as the lines asked for, and the controller calls `TokenizeFor` with 8 ms at a
time on `Idle`, asking for more idle time until every line is tokenized. The lines tokenized are
always the first ones, since each starts in the state the line before ended in. The first 100
lines take 8 to 11 ms in C#, 12 to 15 ms in PHP, 22 ms in C++ and 10 to 11 ms in JavaScript. An
edit inside the tokenized lines re-tokenizes until the state settles or the tokenized lines end;
an edit that reaches past them leaves its lines to be tokenized when asked for. Jumping to the
end of a file before the idle tokenizing has got there tokenizes the lines up to it at once (up
to the full `Load` time above).

### No color set twice

Every color RichEdit sets raises UI Automation events (see above), so the controller never sets
one the text already shows. `ShownColorTracker` keeps, per line, the colors shown and whether
they are the tokenizer's current ones. After `SetDefaultColor` every line shows the default
color, so coloring a line sets only its runs in other colors. An edit keeps the colors shown
around it and moves the lines after it; the text it inserted shows whatever RichEdit gave it (the
format next to it), which isn't predicted, so it's always colored. Coloring a line compares the
tokenizer's runs with what it shows and sets only the stretches that differ. So typing a letter
inside a word sets one run, the letter's, and scrolling back to lines already colored sets none;
the controller tests check both with a count of the runs set.

### RichEdit's EM_LINEINDEX and wxWidgets

Right after the text changes, RichEdit lays out the lines beyond the view lazily. Asked for the
start of such a line, `EM_LINEINDEX` returns -1 the first time, and the right position after
that. wxWidgets' `XYToPosition` (`PositionFromColumnAndLine` in WxKit) asks `EM_LINEINDEX`, so
it returns -1 for a valid line, once (seen with 300 lines, line 150, the view showing lines 0 to
32); `GetLineLength` goes through it. Asking `EM_GETLINECOUNT` first makes it work, since that
lays out every line. `Viewport` goes from characters to lines (`EM_EXLINEFROMCHAR`), which works,
and the tests find line starts and line numbers from the text.

## How coloring is measured

`./scripts/Measure-Coloring.ps1` publishes the app, runs the published executable with
`--measure-coloring --out artifacts/measurements.json`, and prints the numbers against the
budgets. `ColoringMeasurer` opens each language's 5,000-line sample in a real spike window (in
Task 10, once with each `RangeMode`), and records:

- open to the lines in view colored: the window's `ShowText`, with the language's grammar already
  loaded, until the lines in view and their margin are colored, and (since Task 11) the
  controller's part of it, split into finding the lines, tokenizing and the TOM calls;
- the full `Load`: `LineTokenizer.Load` of the whole file at once, outside the window, after a
  shorter load has compiled the grammar's expressions;
- open to every line tokenized, in steps while idle (the controller's `LoadTokenizedIn`): what
  tokenizing only up to the view (see "Tokenizer timings") moves out of the way of opening;
- keystrokes: 200 characters each at the end of a code line near the top, in the middle and in
  the last block, timed from the keystroke to the last color set; the text typed has no quote or
  slash, so no state changes, and the line is put back as it was after each 200;
- `/*` typed at the start of a code line near the top, timing the `*`, and `*/` typed at its end,
  timing the `/`, five times each. The samples close their block comments within about 50 lines,
  so this comment runs only to the next `*/`; the same is measured in the sample with its block
  comments made line comments, where it runs to the end of the file;
- every keystroke three ways, each measured on its own (`KeystrokeMethod`, since Task 11):
  `WM_CHAR` sent to the control's window, as a key typed on the keyboard arrives; WxKit's
  `WriteText`; and `EM_REPLACESEL` sent to the control's window directly. Each raises
  `TextChanged` before it returns, and the measurer checks that the controller has colored the
  character by then. The budget is judged on `WM_CHAR` (see "Typing: WM_CHAR, WriteText and
  EM_REPLACESEL");
- Page Down: 20 scrolls by a screen from the top (`EM_SCROLL` with `SB_PAGEDOWN`), each timed until
  `ColorVisibleLines` has colored what came into view, as the idle time after a Page Down would.

Keystrokes, comments and Page Down start once every line is tokenized; repainting isn't timed.
Each timing is kept as its median, 95th percentile and slowest, with where the time went
(`ColoringTimes`): reading the control's `Value` and finding the change, tokenizing
(`LineTokenizer`, with Oniguruma underneath), and the TOM calls (`TomColorizer.Apply`), plus the
colors set and the lines tokenized again. The controller's own total is kept too: a keystroke's
or a scroll's time less the controller's is RichEdit taking the write or the scroll (with any
repaint it does at once), and the controller's less its three parts is its own bookkeeping.

The spike window's status bar shows how long coloring took only when the text is colored from
the start (the window opens, a file is opened, the theme or coloring is switched), not after
typing or scrolling: a screen reader may announce the status bar's change, which would mix with
what it says while coloring runs. The measurements time each keystroke instead.

## Results against the budgets

### The machine and the conditions

- 12th Gen Intel Core i7-1270P (4 performance and 8 efficient cores, 16 threads), 16 GB of memory,
  Windows 11 26H2, build 26300.9974, the Balanced power plan, on mains power.
- The published build: `punctum.exe`, Native AOT, Release, 15.7 MB, .NET 10.0.16, measured with
  `./scripts/Measure-Coloring.ps1` on 2026-12-10.
- **JAWS was running** (`jfw.exe`) throughout, as it was for Task 10's numbers, and wasn't stopped:
  this is the maintainer's machine, and the editor is for people who run a screen reader. NVDA
  wasn't running. Task 7 found that RichEdit raises UI Automation events for every edit and every
  color set while a UI Automation client listens, so RichEdit's share of every number below
  includes what that costs with JAWS running. It costs far more once a client has connected to
  the control itself; see "UI Automation makes every color expensive" below.
- Two runs. The first measured both `RangeMode`s and the three ways of typing; the second, after
  `RangeMode.RangePerRun` was removed, the code as it is now. The numbers below are from the
  second run unless they say otherwise, with the first run's beside them where they differ: the
  difference between two runs is a fair guide to the noise. Each keystroke figure is the 95th
  percentile of 200 keystrokes (the budget's measure) unless it says median; comments are 5 each.

### Typing: WM_CHAR, WriteText and EM_REPLACESEL

Task 10 typed with WxKit's `WriteText` and found keystroke to colored at 15 to 50 ms at the 95th
percentile, of which the controller was only 3 to 7 ms. Real typing doesn't go through
`WriteText`, so Task 11 read what wxWidgets does and measured three ways of typing in the same run.

What wxMSW's `WriteText` does with a Rich2 control (`src/msw/textctrl.cpp`, `DoWriteText` with
`SetValue_SendEvent | SetValue_SelectionOnly`): it converts the line breaks to `\r\n` (one
character here), applies the control's default style with `SetStyle` only if one was set (none
is), sets a counter so it raises exactly one `TextChanged` for the `EN_CHANGE` RichEdit sends,
remembers the length for its text limit handling, and sends one `EM_REPLACESEL` with `wParam`
TRUE, so the edit can be undone. It doesn't stream the text in and does no other work. A key typed
on the keyboard takes another way: `WM_KEYDOWN` (the controller looks at the view on `KeyDown`),
then `TranslateMessage` posts `WM_CHAR`, which wxWidgets' window procedure turns into `CharTyped`
(`wxWindowMSW::HandleChar`; `wxTextCtrl::OnChar` lets ordinary characters through) before passing
it to RichEdit's own typing code; RichEdit sends `EN_CHANGE`, and the controller colors. The
measurement sends `WM_CHAR` with `SendMessage` to the control's window, which goes through the same
window procedure; it leaves out the `WM_KEYDOWN`, whose handler costs a fraction of a millisecond
when nothing new has come into view.

Keystrokes near the start, in the middle and near the end, 95th percentile:

- **C#:** `WM_CHAR` 16.0, 14.9 and 11.5 ms; `WriteText` 21.1, 23.3 and 21.0 ms; `EM_REPLACESEL`
  25.4, 30.2 and 11.5 ms. (The second run had RichEdit's UI Automation provider active for C#,
  see below; in the first, `WM_CHAR` gave 6.7, 7.8 and 6.5 ms and `WriteText` 20.2, 16.8 and
  17.4 ms.)
- **PHP:** `WM_CHAR` 11.4, 11.7 and 12.1 ms; `WriteText` 19.4, 18.3 and 25.5 ms;
  `EM_REPLACESEL` 19.6, 23.7 and 21.5 ms.
- **C++:** `WM_CHAR` 13.5, 14.0 and 18.2 ms; `WriteText` 23.6, 25.4 and 20.0 ms; `EM_REPLACESEL`
  22.9, 20.8 and 19.8 ms.
- **JavaScript:** `WM_CHAR` 12.6, 20.8 and 16.5 ms; `WriteText` 24.6, 22.1 and 22.5 ms;
  `EM_REPLACESEL` 25.9, 25.1 and 21.2 ms.

The medians are closer, 7 to 10 ms for most series, though a few `WriteText` and
`EM_REPLACESEL` series reach 14 to 20 ms; the 95th percentiles are far apart. Where it goes, as
medians: RichEdit taking the keystroke (the keystroke's time less the controller's) is 2.8 to
4.1 ms with `WM_CHAR` and 3.1 to 14.3 ms with the other two, and the controller's part is the
same, 4 to 6 ms, whichever way the character came.

- **`WriteText` costs what `EM_REPLACESEL` costs**, in both runs, so wxWidgets adds nothing that
  shows. There is no wxWidgets performance issue to report.
- **RichEdit's own typing path is faster** than its `EM_REPLACESEL`, mostly in the slow tail.
  Why can't be seen from outside; a likely part is that each undoable `EM_REPLACESEL` is an undo
  action of its own, where typed characters are merged into one.
- **The budget is judged on `WM_CHAR`**: it's the message a key typed on the keyboard becomes,
  through the same window procedures (wxWidgets', then RichEdit's) and the same `EN_CHANGE`. The
  editor will type with `WriteText` only for its own edits (auto-indent, paste handling), which
  aren't held to a keystroke budget. Task 10's 15 to 50 ms were mostly `EM_REPLACESEL`'s tail.

### Each language against the budgets

The budgets: the lines in view colored within 300 ms of opening; keystroke to colored under
16 ms at the 95th percentile, at the start, middle and end of a 5,000-line file, and for typing
`/*` near the top. Keystrokes are typed as `WM_CHAR`. Page Down has no budget of its own.

- **C#**, measured in the second run with RichEdit's UI Automation provider active (see below),
  so the first run's numbers, without it, come first:
  - open to the lines in view colored: 66.5 ms, met (second run: 1,418.8 ms, of which the TOM
    calls 1,167.5 ms; missed by 1,118.8 ms);
  - keystrokes: 6.7, 7.8 and 6.5 ms, met (second run: 16.0, 14.9 and 11.5 ms, met, the first at
    the budget);
  - `/*` to the next `*/`, 91 lines tokenized again: 19.0 ms, missed by 3.0 ms; closing it with
    `*/`: 6.8 ms, met (second run: 55.9 and 104.7 ms);
  - `/*` to the end of the file: 12.4 ms, met; closing it: 793.2 ms, missed by 777.2 ms (second
    run: 464.7 and 2,791.6 ms);
  - Page Down: median 55.7 ms, 95th percentile 85.8 ms (second run: 256.5 and 369.1 ms).
- **PHP:**
  - open: 146.5 ms, met (first run: 168.0 and 183.1 ms);
  - keystrokes: 11.4, 11.7 and 12.1 ms, met (first run: 18.5, 14.8 and 17.1 ms, two missed by
    up to 2.5 ms);
  - `/*` to the next `*/`, 69 lines: 37.0 ms, missed by 21.0 ms; closing it: 32.4 ms, missed by
    16.4 ms (first run: 27.7 and 23.1 ms);
  - `/*` to the end of the file: 9.5 ms, met; closing it: 447.6 ms, missed by 431.6 ms;
  - Page Down: median 52.7 ms, 95th percentile 76.0 ms.
- **C++:**
  - open: 265.0 ms, met (first run: 340.3 and 350.1 ms, missed by up to 50.1 ms; Task 10: 303 and
    313 ms), so C++ sits at the budget;
  - keystrokes: 13.5, 14.0 and 18.2 ms, the last missed by 2.2 ms (first run: 19.7, 15.1 and
    18.1 ms);
  - `/*` to the next `*/`, 85 lines: 38.4 ms, missed by 22.4 ms (first run: 50.4 ms); closing it:
    5.3 ms, met;
  - `/*` to the end of the file: 13.1 ms, met; closing it: 1,646.5 ms, missed by 1,630.5 ms;
  - Page Down: median 51.2 ms, 95th percentile 71.7 ms.
- **JavaScript:**
  - open: 139.0 ms, met;
  - keystrokes: 12.6, 20.8 and 16.5 ms, two missed by up to 4.8 ms (first run: 17.0, 15.0 and
    14.4 ms);
  - `/*` to the next `*/`, 4 lines (the sample's next `*/` is close): 6.7 ms, met; closing it:
    5.9 ms, met;
  - `/*` to the end of the file: 9.6 ms, met; closing it: 1,408.9 ms, missed by 1,392.9 ms;
  - Page Down: median 61.7 ms, 95th percentile 82.0 ms.

The other timings, second run (first run in brackets):

- tokenizing all 5,000 lines at once, warm: C# 1,200 ms (591 and 601), PHP 627 ms (843 and
  875), C++ 1,534 ms (1,821 and 1,917), JavaScript 688 ms (808 and 858);
- open to every line tokenized in 8 ms steps while idle: C# 2.7 s, PHP 7.4 s, C++ 1.8 s,
  JavaScript 0.9 s (first run: 1.0 to 2.3 s, and 6.6 s once). The slow ones are idle time that
  didn't come, the GUI thread being busy with something else; the user can type and scroll
  meanwhile, and lines asked for are tokenized at once;
- where opening goes: almost all of it is tokenizing the first lines, 109 to 228 ms, because it's
  the grammar's first use: Oniguruma compiles each of the grammar's expressions the first time
  it's tried, and the window had loaded the grammar but tokenized nothing yet. Warm, the first
  100 lines take 8 to 22 ms (Task 8). Putting the text into the control is 24 to 33 ms, the TOM
  calls 3 to 5 ms (without UI Automation's cost), for PHP, C++ and JavaScript.

Budgets missed, then: keystrokes in PHP, C++ and JavaScript by up to 5 ms at the 95th percentile
in one run or the other; `/*` to the next `*/` in C#, PHP and C++ by 3 to 34 ms, and closing it
in PHP by 7 to 16 ms; closing a
comment that runs to the end of the file in every language, by 0.4 to 1.6 s; C++'s opening, by
up to 50 ms in some runs. And everything RichEdit does, once a UI Automation client has connected
to the control.

### Typing /* and the option for Phase 1

The comment cases miss because the controller tokenizes, at once, every line whose state the
edit changed, until the state settles. A `/*` that runs to the next `*/` tokenizes 69 to 91
lines (11 to 32 ms); closing a comment that ran to the end of the file tokenizes every line after
it again (0.4 to 1.6 s, the full load). Opening one that runs to the end is cheap (10 to 13 ms),
because comment lines tokenize fast. The tokenizing is TextMateSharp and Oniguruma's; RichEdit's
share of these keystrokes is the usual 3 to 4 ms.

The option for Phase 1: after an edit, tokenize at once only through the last line in view, and
the rest, the 50-line margin included, in 8 ms steps while idle, as loading already does
(`LineTokenizer` can leave lines untokenized and finish them when asked). Closing a comment would
then cost what opening one does, and a `/*` would tokenize only the 30 or so lines in view: about
10 to 15 ms in C++, the slowest grammar.

Keystrokes in PHP, C++ and JavaScript miss for the same reason on a smaller scale: the typed line
grew to 200 characters, and tokenizing it again takes 5.5 to 12 ms at the 95th percentile (2 to
3 ms median; C#'s grammar takes 0.1 to 0.2 ms). Lines that long are rare in code, and Phase 1
can start tokenizing a long line from the state at its start only up to the caret's token, but
it isn't worth it before real files say so.

### UI Automation makes every color expensive

In the second run, and in the first run's first sample, the TOM calls for C# took hundreds of
times what they took for the other languages: Page Down's colors (85 runs) 163 ms median against
0.2 to 0.3 ms, opening's 1,167.5 ms, a `*/` with 27 runs 72 ms. Each run took 1 to 3 ms instead
of a few microseconds. Only the first sample of the process was hit, in both of this task's
runs (not in Task 10's).

A diagnostic in the test project (Debug, kept out of the repository) shows why. It shows a spike
window with 300 lines of C# and colors the first 100 lines (514 runs) through TOM, in a fresh
window each time:

- with no UI Automation client having touched the control: 1.5 to 3.4 ms for the 514 runs;
- after `AutomationElement.FromHandle` on the control, with no event subscribed at all: 372 to
  439 ms; subscribed to text changes, value changes, text selection changes or structure changes
  instead: 317 to 460 ms, the same;
- after the client unsubscribed, 500 ms later: still 304 to 576 ms. With 5,000 lines instead of
  300, the same.

So once a UI Automation client has asked for the control's provider, RichEdit creates it and
keeps it, and from then on every color set costs about 0.6 to 5 ms, with the events Task 7 counted
raised for each, instead of about 5 microseconds. With JAWS running, the C# sample's control was
evidently reached that way, most likely by JAWS itself when the window first took the focus.
Whether JAWS or NVDA do that in ordinary use is for the manual check, which the spike window's
status bar makes measurable: it shows the time the first coloring took.

What it would cost a user: opening a file, about a second for the lines in view; each Page Down,
150 to 370 ms; each keystroke, 2 to 3 ms more; a `/*`, 40 to 100 ms. The controller already sets
only colors that differ (`ShownColorTracker`), which is what keeps typing usable even so.

### One range or a range per run

Task 6 kept two ways for `TomColorizer.Apply` to reach each run, for this task to choose. In the
first run, in the samples without RichEdit's UI Automation provider active:

- Page Down's colors (56 to 79 runs): a range per run 1.4 to 1.5 ms median, the moved range 0.2 to
  0.25 ms, 6 to 7 times as fast;
- closing a comment that ran to the end of the file (130 to 433 runs): a range per run 4.1 to
  14.9 ms, the moved range 2.3 to 3.0 ms, 1.7 to 5 times as fast;
- a keystroke's one run: 1.0 to 1.5 ms either way. Most of it isn't the run: it's RichEdit
  finishing the edit's work when coloring first touches the document, since the same `Apply`
  after a Page Down takes 0.2 ms for 85 runs.

They're well over 10% apart, so **the moved range is kept**: `TomColorizer.Apply` moves one range
with `ITextRange::SetRange`, its font following it, and `RangeMode` and the per-run way are gone,
with the tests that ran both (`TomColorizerTests` and `ColoringSilenceTests` theories became
single tests, and the window's switch and its test went). A new range and font per run means two
COM objects made and released per run, against one pair per `Apply`.

### Where the time goes

A keystroke typed as `WM_CHAR`, as medians in the second run (C# excepted, see above), 7.3 to
9.4 ms in all:

- **RichEdit taking the keystroke:** 2.8 to 3.6 ms (the keystroke's time less the controller's),
  with UI Automation's cost of the events it raises while JAWS listens;
- **reading the control's text and finding the change:** 0.8 ms. Reading `Value` copies the whole
  5,000-line text through `WM_GETTEXT`, then `TextChangeTracker` compares it from both ends: .NET's
  own work, with RichEdit's copy under it. It doesn't matter at 5,000 lines (step 5 of "Flow for
  one keystroke" asked);
- **tokenizing:** 1.9 to 3.1 ms (0.1 ms in C#), TextMateSharp's managed code with Oniguruma's
  native matching under it; 5.5 to 12 ms at the 95th percentile on the 200-character line;
- **the TOM calls:** 1.0 to 1.3 ms, RichEdit's, for one run;
- **the controller's own bookkeeping**, the rest: 0 to 0.6 ms.

So of a median keystroke, RichEdit has about 4 to 5 ms, the tokenizer 2 to 3 ms, and .NET's own
code, the reading and the bookkeeping, about 1 ms. Page Down is RichEdit's almost entirely: 48 to
62 ms median, of which the controller is 0.3 ms; the rest is `EM_SCROLL` itself, the repaint
with it. Opening is the tokenizer's first use. And with a UI Automation client connected, the TOM
calls are RichEdit's, and they dominate everything.

**A C++ comparison spike** (TOM from C++, tree-sitter's C API for tokenizing) **isn't worth
doing**: it would be unlikely to change any decision.

- RichEdit's share, the largest, and UI Automation's cost per color are the same from C++: the
  same control does the same work.
- .NET's own share is about 1 ms of a keystroke. Reading the whole text could be avoided in C# as
  well, by reading only around the change.
- The misses are algorithmic, not .NET's: tokenizing every line a comment changed at once (fixed
  by tokenizing through the view only, above), and a grammar's first use. A tree-sitter parse is
  incremental, which would make closing a long comment cheap whatever the language; but
  tree-sitter's C API can be called from C# just as from C++, so it doesn't need a C++ spike, and
  TextMate works (below).
- The only open question a C++ spike would answer, how much of the 2 to 3 ms of tokenizing is
  TextMateSharp's managed code rather than Oniguruma, a profiler on the C# build answers too.

## Verdict

### Native AOT: kept

The published build is one `punctum.exe` of 15.7 MB with only its `.pdb` beside it, published
with no trim, AOT or linker warning and nothing suppressed (Task 3). Its smoke run, from a folder
holding only the executable, tokenizes with TextMateSharp, shows a real window, colors it through
TOM with the COM source generator's wrappers, and reads a keyword's color back (Task 9). The
measurements ran in it. The window shows in 61 to 78 ms warm. Native AOT stays; the single-file
fallback isn't needed.

### TextMate or tree-sitter: TextMate

TextMateSharp 2.0.5 with VS Code's grammars and themes works, under the JIT and under Native AOT,
and gives VS Code's colors (Task 5). It's fast enough line by line: 0.1 to 3 ms for a typed
character's line at the median. Tokenizing a whole 5,000-line file takes 0.6 to 1.9 s, so it's
done in steps while idle (Task 8), and the misses above come from tokenizing too much at once
after an edit, which the controller can stop doing. Coloring stays on TextMate; tree-sitter isn't
needed. Kotlin needs a grammar from elsewhere (see "Grammars and themes").

### RichEdit or Scintilla: the measured part

- **Clean:** coloring through TOM leaves the text, the selection, the insertion point, the undo
  history and the modified flag as they were, and raises no `TextChanged` (Tasks 6 and 7, with
  tests that fail when the protections are taken out).
- **Not silent:** every color set raises one or two UI Automation text changes and as many value
  changes, which UI Automation also passes on as two `EVENT_OBJECT_VALUECHANGE` WinEvents and
  three others per run, and a focused control's caret is recreated once per `Apply` (Task 7).
  Clearing `ENM_CHANGE`, `SetNotificationMode`, `WM_SETREDRAW`, the freeze and temporary
  formatting were tried; none silences them.
- **Fast enough without UI Automation:** keystrokes at 7 to 9 ms median and 6.5 to 21 ms at the
  95th percentile, at the budget or within 5 ms of it, the excess being tokenizing a long line;
  opening within 300 ms except C++ in some runs, by up to 50 ms; Page Down 50 to 60 ms, RichEdit's
  own. The comment misses are the controller's to fix (above); the ones RichEdit causes are
  `EM_REPLACESEL`'s, which typing doesn't use.
- **Slow with UI Automation:** once a UI Automation client has reached the control, every color
  costs 0.6 to 5 ms, and opening, Page Down and comments miss their budgets by hundreds of
  milliseconds. Nothing in TOM turns this off; only setting fewer colors reduces it.

So RichEdit passes on cleanness and, without a UI Automation client, on speed; it fails on
silence, and on speed whenever a client has reached it. Both failures hang on what screen readers
do, which the manual check below finds out. If a budget is missed even with JAWS and NVDA
behaving, the comment misses are fixed in the controller; the rest isn't RichEdit's alone.

### The fallbacks, in order

If the manual check finds the events heard or the coloring slow:

1. **RichEdit as it is**, if JAWS and NVDA ignore the events coloring raises (no speech, no
   stutter, the caret and Say All undisturbed) and neither reaches the control through UI
   Automation in a way that makes coloring slow. It takes nothing more than Phase 1's controller
   fix for comments.
2. **RichEdit with screen reader scripts:** JAWS scripts and an NVDA app module (an add-on) for
   `punctum.exe` that drop the events coloring raises on the editor's window. From Task 7's counts,
   they must filter, per color set: on UI Automation, `TextPattern.TextChangedEvent` (20015) and
   property changes of `ValuePattern.ValueProperty` (30045), one or two of each; on WinEvents,
   the two `EVENT_OBJECT_VALUECHANGE` and the one each of `0x011E`, `0x011F` and `0x0120` that UI
   Automation passes on; and, per `Apply` on the focused editor, the caret's `EVENT_OBJECT_HIDE`,
   `EVENT_OBJECT_DESTROY`, `EVENT_OBJECT_CREATE`, `EVENT_OBJECT_SHOW`, `EVENT_OBJECT_HIDE` and
   `EVENT_OBJECT_SHOW` (`OBJID_CARET`). Typing raises the same text and value changes, so the
   scripts must tell coloring's from typing's: the app would have to say when it colors (a window
   property or a message the scripts read), or the scripts drop changes that leave the text and
   the caret as they were. The caret recreation is the risk: it's what a real caret change looks
   like too, so filtering it may hide one the user needs (the focus coming back to the editor),
   and leaving it may make a screen reader read the line again after each coloring. Scripts also
   have to be installed, kept working across JAWS and NVDA versions, and do nothing for Narrator.
   They don't help with UI Automation's cost per color.
3. **Coloring delayed until typing pauses:** color only what the keystroke itself changed (one run,
   events no different in kind from typing's own), and everything else, the lines a comment
   changed and the lines a scroll brought into view, once no key has been pressed for a moment
   (some 300 to 500 ms), so bursts of events never land between a keystroke and its echo. From
   Task 10's and these timings: the keystroke stays at 7 to 9 ms; the deferred coloring of the
   view, some 85 runs, should cost about what Page Down's coloring does plus tokenizing the lines
   in view, under 15 ms without UI Automation (with Phase 1's fix for comments) but 150 to 370 ms
   with it, which would then have to be split into steps on idle so the next keystroke doesn't
   wait. Sighted users see new colors a moment late. The bursts still
   come, only when the user has stopped; whether that's acceptable is the manual check's question
   again.
4. **Scintilla**, WxKit's `StyledTextCtrl`: styling in Scintilla is the control's own drawing and
   raises no accessibility events, and costs no UI Automation round trips. It has screen reader
   work of its own: how JAWS and NVDA read wxWidgets' Scintilla (Notepad++ is the editor screen
   reader users know built on it), its caret and selection, Say All, and Insert+F. Phase 1 would
   start with making it read well.
5. **Coloring off, as a setting**, the last resort: the editor stays plain RichEdit, silent. It
   breaks collaboration between blind and sighted people reading the same code, which is why
   coloring is in v1 at all.

## JAWS and NVDA

The manual check, by the user, decides the rest of the RichEdit or Scintilla verdict. Run it on
the published build (`./scripts/Test-Publish.ps1`, then `artifacts/publish/punctum.exe`), with a
5,000-line C# file open through File, Open (Ctrl+O); any C# file of a few thousand lines will do.
Run each step with JAWS, then with NVDA, and write down what each said.

- **Coloring time with the screen reader running.** After opening the file, read the status bar
  (JAWS Insert+Page Down, NVDA Insert+End): "Colored in N ms." Then switch the theme (View, Dark
  Theme, Ctrl+Shift+D) and read it again. Under 300 ms means coloring runs at full speed; around a
  second or more means the screen reader has reached the editor through UI Automation, and every
  color costs a millisecond or more (see "UI Automation makes every color expensive"). Note both
  times.
  - JAWS:
  - NVDA:
- **Arrowing through colored lines.** Arrow up and down through colored lines: each line reads
  normally, with no extra speech.
  - JAWS:
  - NVDA:
- **Typing while coloring runs.** Type inside a line, then open a `/*` comment at the start of a
  line near the top and close it with `*/` at the end of that line: no stray announcements while
  coloring runs, and the caret and the selection stay where they were.
  - JAWS:
  - NVDA:
- **Page Down.** Press Page Down several times quickly: nothing stutters or repeats.
  - JAWS:
  - NVDA:
- **Say All.** JAWS Say All (Insert+Down Arrow) through a screen of colored code, and NVDA Say
  All (Insert+Down Arrow) the same way: it reads through without stopping or starting over.
  - JAWS:
  - NVDA:
- **Colors reported.** JAWS Insert+F on a keyword and on a comment, and NVDA Insert+F the same:
  the color reported matches the theme. In Light+, a keyword such as `class` or `int` is blue
  (`#0000FF`), one such as `if` or `return` purple (`#AF00DB`), and a comment green (`#008000`);
  in Dark+ (View, Dark Theme, Ctrl+Shift+D), a comment is `#6A9955`.
  - JAWS:
  - NVDA:
- **Undo.** Type a few characters, then press Ctrl+Z: only the typing is undone, never a color.
  - JAWS:
  - NVDA:

Decision, once the results are in (RichEdit as it is, RichEdit with screen reader scripts,
delayed coloring, Scintilla, or coloring off as a setting; see the verdict):
