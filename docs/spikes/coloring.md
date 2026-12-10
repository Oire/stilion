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

Checked in a Debug build, with both ways of reaching runs (`RangeMode.RangePerRun`, a new range
per run, and `RangeMode.MovedRange`, one range moved with `SetRange`, whose font follows it):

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
budgets. `ColoringMeasurer` opens each language's 5,000-line sample in a real spike window, once
with each `RangeMode`, and records:

- open to the lines in view colored: the window's `ShowText`, with the language's grammar already
  loaded, until the lines in view and their margin are colored;
- the full `Load`: `LineTokenizer.Load` of the whole file at once, outside the window, after a
  shorter load has compiled the grammar's expressions;
- open to every line tokenized, in steps while idle (the controller's `LoadTokenizedIn`): what
  tokenizing only up to the view (see "Tokenizer timings") moves out of the way of opening;
- keystrokes: 200 characters each at the end of a code line near the top, in the middle and in
  the last block, written with `WriteText`, which raises `TextChanged` as typing does, and timed
  from the write to the last color set; the text typed has no quote or slash, so no state changes;
- `/*` typed at the start of a code line near the top, timing the `*`, and `*/` typed at its end,
  timing the `/`, five times each. The samples close their block comments within about 50 lines,
  so this comment runs only to the next `*/`; the same is measured in the sample with its block
  comments made line comments, where it runs to the end of the file;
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
