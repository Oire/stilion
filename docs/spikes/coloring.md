# Coloring spike results

What the coloring spike (`docs/plans/completed/001-coloring-spike.md`) found: whether the app publishes as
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
  `GregsEx`, so `StaticLink.libonigwrap` wouldn't apply to it. TextMateSharp 3.0.1 was on nuget.org
  by then, and the spike kept 2.0.5: loading a grammar and tokenizing its first line was several
  times slower in 3.0.1 (<https://github.com/danipen/TextMateSharp/issues/147>), and opening a file
  is the tightest budget here.
- **Since Phase 1's Task 16a: TextMateSharp 3.0.2.** It matches with GregsEx 0.7.2, a managed regex
  engine for Oniguruma's syntax, which it depends on and which Native AOT compiles into the
  executable like any managed code, so `StaticLink.libonigwrap` is gone. 3.0.2 parses each regex
  once per grammar (danipen/TextMateSharp#152), which brings the first line back to 2.0.5's time,
  and is built against GregsEx 0.7.2 (#151); 3.0.1 throws `MissingMethodException` with 0.7.2
  (sebastienros/gregsex#56), so GregsEx comes through TextMateSharp, never on a version of its own.
  The numbers are in "Moving to TextMateSharp 3.0.2 (Phase 1)" below.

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
- Executable size at Task 3: 14.1 MB (14,779,392 bytes), WxKit, wxWidgets, Oniguruma and the
  bundled grammars and themes included; 15.7 MB once the window, the measurer and the UI
  Automation work were added (Task 12). Without Native AOT the same app is much bigger, not
  smaller (measured after the spike, `PublishAot` false, `PublishSingleFile` true,
  `IncludeNativeLibrariesForSelfExtract` true): 46.0 MB framework-dependent, and 119 MB
  self-contained, against 15.7 MB with Native AOT. The non-AOT file carries `wxkitnative.dll`
  and the Windows SDK's .NET projections whole, where Native AOT trims what the app doesn't use.
- Startup time to the window at Task 3, before the window had menus, themes and a controller,
  from starting the published executable with no arguments until its process has a main window:
  196 ms on the first (cold) start, then 61 to 78 ms; not measured since. At Task 3, before the
  smoke run showed a window, the whole `--smoke` run (start, grammar and theme load, tokenizing,
  exit) took 68 to 75 ms published, against 176 to 255 ms for the Debug build under the JIT.

## Grammars and themes

`GrammarCatalog` finds a file's grammar among the 51 grammar packages bundled in
`TextMateSharp.Grammars` 2.0.5 (VS Code's own; 3.0.2's since Task 16a), and loads its themes.

- The extensions the spike needs resolve to: `.cs` to `source.cs`; `.php` to `text.html.php`;
  `.cpp`, `.h` and `.hpp` to `source.cpp`; `.js` to `source.js`.
- A grammar is found through the language that claims the extension, then that language's
  grammar. `RegistryOptions.GetScopeByExtension` can't be used: it returns the first grammar of the
  package the language is in, not the language's own, so `.cpp` gets `source.c` and `.js` gets
  `source.js.jsx` (reported as danipen/TextMateSharp#148, fixed by
  <https://github.com/danipen/TextMateSharp/pull/150>, merged on December 11, 2026, for the next
  3.x release, and shipped in 3.0.2). Punctum keeps going through the language even so, since PHP
  files start in another grammar than the language's own (below).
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

Phase 4's method navigation (F7, Shift+F7) uses the language server's document symbols, and falls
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
- **Kotlin: yes, in the name's own scope** (Phase 1, Task 20, with the grammar of
  `fwcd/vscode-kotlin` that Punctum carries). A declared function or method name is
  `entity.name.function.declaration.kotlin`, generic, `suspend` and extension functions
  (`fun String.ext()`) included; a call is `entity.name.function.call.kotlin`, a member call
  (`this.qux(2)`, `a.b.qux(3)`) and a constructor call (`A()`) too. An anonymous function
  (`fun(x: Int) = x`) has no name to find.

## Coloring through TOM

Phase 1 moved this into WxKit: see "Coloring through WxKit's SetStyles (Phase 1)" below.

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
the events a screen reader hears (see the next section). With no `TextChanged` raised while
coloring, `IsColoring` guarded nothing (and an edit's text, compared with the shadow copy, would
have been unchanged anyway), so it was removed in the review of the spike.

## Coloring through WxKit's SetStyles (Phase 1)

WxKit 0.2.0-preview.5 added `TextCtrl.SetStyles` (trypsynth/wxkit#38), which does in WxKit's native
shim, through TOM, what `TomColorizer` did: one range moved from run to run, the document frozen,
undo suspended, the modified flag kept, `ENM_CHANGE` off, the control drawn once. Phase 1's Task 1a
moved coloring onto it (the user's decision) and deleted `TomColorizer`, `ITextRange` and
`ITextFont`. `TextColorizer` turns the controller's runs into `TextStyleRange`s, one `TextStyle` per
color, and reads colors back with `GetStyle`; `ShownColorTracker` still decides what to set, since
`SetStyles` doesn't skip a color the text already shows. `ColoringLeavesEditingAloneTests` prove in
the editor as Punctum builds it what `TomColorizerTests` proved, a backward selection's caret and
the scroll position added, and the silence tests pass unchanged.

One difference: `SetStyles` styles the text up to `LastPosition`, not RichEdit's final paragraph
mark after it, which `TomColorizer`'s whole-story range reached. Text written after a final line
break, or into an empty editor, takes that mark's format, the control's own color (black, on Dark+'s
dark background). The controller colors all written text anyway; with no controller (coloring off,
no grammar), the spike window gives text an edit adds at the end the default color.

The measurements, on the same machine as the spike's, on 2026-12-17, the published build
(18.3 MB), **with JAWS running** throughout and NVDA not: one run with `TomColorizer` just before the
change, then two with `SetStyles`. 95th percentiles of `WM_CHAR` keystrokes (200 each) at the start,
middle and end; comments are 5 each, opened and closed; "to the end" is the comment that runs to the
end of the file, opened and closed. The `SetStyles` calls' share is the controller's "applying"
time, as the TOM calls' was.

- **C#:** `TomColorizer`: open 80.8 ms (TOM 3.1 ms); keystrokes 5.5, 5.7 and 5.2 ms; comment 16.4
  and 4.9 ms; to the end 15.9 and 848.1 ms; Page Down 76.2 and 104.0 ms. `SetStyles`: open 81.6
  and 71.5 ms (4.7 and 2.8 ms); keystrokes 9.6, 7.5 and 8.0 ms, and 6.5, 5.9 and 6.0 ms; comment
  17.4 and 7.9 ms, and 16.7 and 9.3 ms; to the end 9.9 and 529.0 ms, and 8.7 and 519.5 ms; Page Down
  63.9 and 85.8 ms, and 67.7 and 86.4 ms.
- **PHP:** `TomColorizer`: open 156.8 ms (4.4 ms); keystrokes 10.6, 10.7 and 9.8 ms; comment 15.0
  and 18.7 ms; to the end 9.2 and 415.2 ms. `SetStyles`: open 138.8 and 129.9 ms (4.4 and 2.8 ms);
  keystrokes 11.0, 11.4 and 11.9 ms, and 10.5, 10.0 and 10.1 ms; comment 15.8 and 16.6 ms, and 16.0
  and 15.3 ms; to the end 19.7 and 487.1 ms, and 9.8 and 410.8 ms.
- **C++:** `TomColorizer`: open 254.4 ms (2.9 ms); keystrokes 13.1, 14.8 and 13.5 ms; comment 32.2
  and 4.2 ms; to the end 8.0 and 1,458.1 ms. `SetStyles`: open 251.2 and 250.8 ms (3.3 and 2.5 ms);
  keystrokes 13.8, 12.9 and 12.4 ms, and 13.2, 12.9 and 12.6 ms; comment 34.9 and 4.7 ms, and 32.9
  and 4.9 ms; to the end 25.0 and 1,484.4 ms, and 9.0 and 1,460.6 ms.
- **JavaScript:** `TomColorizer`: open 134.2 ms (2.4 ms); keystrokes 12.8, 15.6 and 12.0 ms;
  comment 5.2 and 5.2 ms; to the end 11.9 and 991.0 ms. `SetStyles`: open 151.7 and 135.0 ms (2.6
  and 2.7 ms); keystrokes 13.7, 8.4 and 9.2 ms, and 13.6, 12.5 and 12.9 ms; comment 5.2 and 4.8 ms,
  and 5.2 and 5.4 ms; to the end 8.6 and 1,010.6 ms, and 8.4 and 947.1 ms.

The `SetStyles` calls cost what the TOM calls did: about 1 ms a keystroke at the median (0.9 to 1.2
ms with `TomColorizer`, 0.1 to 1.4 ms with `SetStyles`), 2.5 to 4.7 ms of opening, 0.2 to 0.3 ms of
a Page Down's 56 to 85 colors, and 2.1 to 2.9 ms for the 130 to 433 colors of closing the comment
that ran to the end. Three cases went over a budget the `TomColorizer` run met, each in one run
only and each in the tokenizer, not in `SetStyles`: in the first run, PHP's and C++'s comment to
the end (19.7 and 25.0 ms, one of five samples tokenizing for 12.7 and 20.2 ms where the others
took 2 to 4 ms; 9.8 and 9.0 ms in the second run), and in the second, PHP's comment by 0.005 ms
(16.005 ms, its `SetStyles` share 1.3 ms against `TomColorizer`'s 1.5 ms; 15.8 ms in the first run).
Phase 0's runs had PHP's comment at 18.9 to 37.0 ms. The budgets missed in every run, with either,
are the ones the spike found: C# and C++'s comment and closing a comment that ran to the end.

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

(This was with RichEdit's own UI Automation provider. Task 12 refused it, and coloring is now
silent but for the caret; see "Refusing RichEdit's own UI Automation provider".)

Checked in a Debug build, both `RangeMode`s, with the same counts in each:

- **UI Automation:** for every run whose color changes, RichEdit's provider raises
  `TextPattern.TextChangedEvent` (`UIA_Text_TextChangedEventId`, 20015) and a property change of
  `ValuePattern.ValueProperty` (`UIA_ValueValuePropertyId`, 30045). Coloring the first 100 lines
  in Light+ (514 runs) gave between 548 and 782 of each per `Apply`; coloring 549 runs in Dark+, in
  a separate diagnostic, between 770 and 1,098 of each: never fewer than one per run, at most two.
  `SetDefaultColor` gave 2 of each. No `TextSelectionChangedEvent`. In practice neither JAWS nor
  NVDA spoke any of these: in a later listening test with RichEdit's own provider in place
  (coloring a line through TOM in a plain test window), both stayed silent. They seem to ignore
  text and value changes that leave the text as it was. The cost per color, below, was the real
  problem.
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
counts, so the build stays green while the manual check decides. (Task 12 took the `Skip` off:
with RichEdit's own UI Automation provider refused, they pass.)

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
(`TextColorizer` over WxKit's `SetStyles` since Phase 1) together. In the spike `Viewport` read the
lines in view from the control (`EM_GETFIRSTVISIBLELINE`, and `EM_CHARFROMPOS` at the bottom left
of the client area followed by `EM_EXLINEFROMCHAR`); since Phase 1 it takes both to character
positions and those to the text's lines through `LineMap` (see "Soft line breaks"). The
controller keeps those lines and 50 more on each side colored. It colors after every
`TextChanged`, and checks the view on `Idle` and `SizeChanged`, whose new size is in place when
its handler runs. A key or a wheel turn scrolls only after its handler, so the idle time after it
is what catches the keyboard and the wheel. (Until the review of the spike the controller also
looked on `KeyDown` and `MouseWheel`, where the view hadn't moved yet.)

### Soft line breaks

`Viewport` takes its line numbers from RichEdit (`EM_GETFIRSTVISIBLELINE`, `EM_EXLINEFROMCHAR`),
and RichEdit ends a line at a soft line break, VT (U+000B), as well as at a paragraph break. In a
rich text control Shift+Enter types one, and wxWidgets' `GetRange` passes it through (it maps only
`\r` to `\n`), while `LineTokenizer`, `ShownColorTracker` and `TextChangeTracker` split lines at
`\n` alone. So each soft break above the view puts the control's line numbers one ahead of the
tokenizer's: the 50-line margin hides up to 50 of them, and beyond that the lines in view go
uncolored. A VT inside a line also reaches the grammar as an ordinary character. `ShowText`'s
`ReplaceLineEndings` leaves VT alone, so only typed or pasted ones do this. This rests on
RichEdit's documented line breaking and wasn't tried in the spike. A known gap for Phase 1:
either refuse the soft break (handle Shift+Enter and insert `\n`, and replace VT in pasted text),
or have `Viewport` map the control's lines to the text's through character positions
(`EM_GETFIRSTVISIBLELINE`, then `EM_LINEINDEX`, then the text line holding that position).
**Phase 1 did both** (Tasks 8 and 12). `EditorPage` types `\n` for Shift+Enter, and a paste
turns VT and `\r` into `\n`; a VT can still come in from a file or a drop, which RichEdit's OLE
callback can't change. `LineMap` (in the Engine) keeps the text's line starts, split at `\n` alone,
up to date with each edit, and `Viewport` takes the first display line in view
(`EM_GETFIRSTVISIBLELINE`, then `EM_LINEINDEX`, or `EM_CHARFROMPOS` at the top left when that
gives -1 right after an edit) and the last (`EM_CHARFROMPOS` at the bottom left) to characters,
and those to `LineMap`'s lines. So soft breaks and wrapped lines move nothing.
**Word wrap (Phase 1).** Users must be able to turn word wrap on and off, as every editor does,
even Windows XP's Notepad; the spike never wraps (`DontWrap`). With wrapping on, RichEdit's line
messages (`EM_LINEFROMCHAR`, `EM_EXLINEFROMCHAR`, `EM_GETLINECOUNT`, `EM_GETFIRSTVISIBLELINE`)
count display lines, so a wrapped line counts as two or more (to be confirmed with a test in Phase
1). Every line number the user sees (the status bar, Go to Line, a language server's diagnostics,
search results) must come from the text's own lines, the tokenizer's, never from the control's.
Otherwise wrapping pushes the count up, as in AkelPad 3.x: a compiler reports a syntax error in
`$x = "hello");` on line 1, but once that line wraps as `$x =` and `"hello");`, the editor's line 1
is only `$x =`, and the error seems to be on line 2. The spike window's status bar takes the line
from `EM_EXLINEFROMCHAR` and `EM_GETLINECOUNT`, which is right only because it never wraps; Phase
1 maps the caret's position to the text's line instead. The same mapping is what `Viewport` needs
for soft line breaks (above), so one fix serves both. Since Phase 1's Task 12, View, Word Wrap
(Alt+Z) wraps lines (`EM_SETTARGETDEVICE`, since wxWidgets can't change `wxTE_DONTWRAP` on a live
control, wxWidgets/wxWidgets#27567), and the status bar, Go to Line and the session count
`LineMap`'s lines, wrapped or not (`WordWrapTests`, and `MainWindowTests` with a wrapped line and
a VT).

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
to the full `Load` time above). Since Phase 1 an edit, too, tokenizes at once only through the
last line in view (see "Tokenizing after an edit only through the view (Phase 1)").

### No color set twice

Every color RichEdit sets is work, and while RichEdit's own UI Automation provider was in use it
raised UI Automation events (see above; Task 12 refused the provider), so the controller never sets
one the text already shows. `ShownColorTracker` keeps, per line of the tokenizer's (it keeps no line
starts of its own), the colors shown and whether they are the tokenizer's current ones. After
`SetDefaultColor` every line shows the default color, so coloring a line sets only its runs in other
colors. An edit keeps the colors shown around it and moves the lines after it; the text it inserted
shows whatever RichEdit gave it (the format next to it), which isn't predicted, so it's always
colored. Comparing two texts puts an edit as far right as it goes, but RichEdit gives a typed
character the format of the one before it: typing `=` after `x ` in `x = 1` inserts the first `=`,
in the variable's color, while the comparison says the second was. So an insertion or a deletion
that could have been made further left counts the characters it could have slid over as inserted too
(`TextChange.SlideLength`), and a replacement, whose start can't be told, its line up to it; before
the review of the spike, the typed `=` kept its neighbor's color until the file was opened again.
Text pasted or typed over a selection takes one format, all of it, so the parts the comparison finds
unchanged (`"red";` when `string t = "red";` replaces `string s = "red";`, or all of it when the
same text is pasted over itself) may show another color too: the controller remembers the selection
at each idle time, before each key and after each edit, and an edit that touches it, its slide
included (pasting `s;\n` over `s;` before a line break puts the new line break past the selection),
counts the whole selection as replaced (`TextChangeTracker.Update(newText, selectionStart, selectionLength)`).
An undo or a redo brings text back in the formats it had when it went, over all the text it brings
back, which the comparison may find mostly unchanged, and whatever coloring has set since: undoing a
paste of the same text after switching to Dark+ brought back Light+'s colors with no change to the
text at all. RichEdit's undo leaves something to redo, and a redo starts with something to redo
(`EM_CANREDO`), so the controller takes an edit with either for an undo or a redo, whichever way it
came (a key, the context menu, `EM_UNDO`), forgets what every line shows
(`ShownColorTracker.Forget`) and colors the lines in view all over again, at about 5 µs a color with
RichEdit's own UI Automation provider refused. The first edit after an undo is taken for one too.
With coloring off, or for a file with no grammar, there is no controller: the spike window takes an
edit for an undo or a redo the same way and sets the theme's default color on all of the text again,
or a deleted line would come back in its syntax colors, or in Light+'s near black on Dark+.
A paste is plain text, or it wouldn't take the format around it: RichEdit pastes the richest format
on the clipboard, and Visual Studio, WordPad and Word put rich text there. wxWidgets' OLE callback
leaves the choice to RichEdit (`QueryAcceptData` returns `E_NOTIMPL`), so code copied from Visual
Studio came in with its syntax colors, wrong with coloring off, and with its background, font, size,
bold and italic with coloring on, which the controller doesn't set back and a screen reader may
announce. Ctrl+V, Shift+Insert and the context menu's Paste all call wxWidgets' `Paste`, which
sends `WM_PASTE`, raised first as `wxEVT_TEXT_PASTE`; the spike window handles it and pastes with
`EM_PASTESPECIAL` and `CF_UNICODETEXT`, so `WM_PASTE` never reaches RichEdit. Text dragged in and
dropped doesn't go that way and still comes in rich; Phase 1 replaces wxWidgets' callback with one
whose `QueryAcceptData` asks for `CF_UNICODETEXT`, which covers both.
Coloring a line compares the tokenizer's runs with what it shows and sets only the stretches that
differ. So typing a letter inside a word sets one run, the letter's, and scrolling back to lines
already colored sets none; the controller tests check both with a count of the runs set.

### RichEdit's EM_LINEINDEX and wxWidgets

Right after the text changes, RichEdit lays out the lines beyond the view lazily. Asked for the
start of such a line, `EM_LINEINDEX` returns -1 the first time, and the right position after
that. wxWidgets' `XYToPosition` (`PositionFromColumnAndLine` in WxKit) asks `EM_LINEINDEX`, so
it returns -1 for a valid line, once (seen with 300 lines, line 150, the view showing lines 0 to
32); `GetLineLength` goes through it. Asking `EM_GETLINECOUNT` first makes it work, since that
lays out every line. `Viewport` goes from characters to lines (`EM_EXLINEFROMCHAR`), which works,
and the tests find line starts and line numbers from the text. Reported as
wxWidgets/wxWidgets#27500.

### Scroll events in WxKit

WxKit 0.2.0-preview.3 raises the `wxEVT_SCROLLWIN_*` events only on `ScrolledWindow`, though
wxWidgets sends them to any window with scroll bars. The pull request
<https://github.com/trypsynth/wxkit/pull/32> (moved from #31) adds them to `Window` (`ScrollWinLineDown`,
`ScrollWinPageDown`, `ScrollWinThumbTrack` and the rest), with tests on a `MultiLine | Rich2`
text control. wxMSW raises them from `WM_VSCROLL` and `WM_HSCROLL`, which RichEdit gets only
from its scroll bars, so on Windows:

- **Raise them:** clicking the scroll bar's arrows or beside its thumb, dragging the thumb,
  `ScrollLines` and `ScrollPages`, and `AppendText`, which scrolls a Rich2 control to its end.
- **Don't:** the keyboard (Page Down, the arrows), the mouse wheel, `ShowPosition`, and RichEdit's
  own messages, `EM_LINESCROLL` and `EM_SCROLL`, which RichEdit scrolls for without a
  `WM_VSCROLL`.
- A handler must call `Skip`, or the control doesn't scroll.

So the events replace none of the controller's checks: `Idle` still catches the keyboard, the
wheel and the control's own scrolling; the events only add the scroll bar, which today `Idle`
catches too. The spike keeps using WxKit from nuget.org, and Phase 1 adds the
events once a WxKit release has them.

On the other platforms a multi-line text control raises none of these events at all, whatever
scrolls it: on Linux, tested under X11 and Wayland, because wxGTK raises them only for windows it
creates with scroll bars of its own, and GTK's text view scrolls itself; on macOS, by the
maintainer's test, for the same kind of reason (the native text view sits in its own scroll view).
It could be fixed in wxWidgets, by connecting the text view's own scrolling (GTK's vertical
adjustment, the macOS scroll view's bounds changes) to these events, but Punctum v1 is Windows only
and colors on `Idle` anyway, so it doesn't need it. The pull request documents what each platform
does.

## How coloring is measured

`./scripts/Measure-Performance.ps1` (`Measure-Coloring.ps1` until Phase 1's Task 29, which added
startup to it; see "Startup and coloring in the published build (Phase 1)") publishes the app, runs
the published executable with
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
  comments made line comments, where it runs to the end of the file. Since Phase 1's Task 14 the
  measurer waits, after each, until the idle time has tokenized every line again, so the comment
  closed runs as far as it would after a pause in typing;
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
what it says while coloring runs. The measurements time each keystroke instead. Since the spike,
the status bar also starts with the caret's line and the line count ("Line 12 of 929."), which
changes only when the line or the count does, so typing within a line and scrolling still leave it
alone.

## Results against the budgets

### The machine and the conditions

- 12th Gen Intel Core i7-1270P (4 performance and 8 efficient cores, 16 threads), 16 GB of memory,
  Windows 11 26H2, build 26300.9974, the Balanced power plan, on mains power.
- The published build: `punctum.exe`, Native AOT, Release, 15.7 MB, .NET 10.0.16, measured with
  `./scripts/Measure-Coloring.ps1` on 2026-12-10.
- **JAWS was running** (`jfw.exe`) throughout, as it was for Task 10's numbers, and wasn't stopped:
  this is the maintainer's machine, and the editor is for people who run a screen reader. NVDA
  wasn't running. Task 7 found that RichEdit raises UI Automation events for every edit and every
  color set while a UI Automation client listens, so RichEdit's share of a number includes that
  cost where JAWS had reached the control's own provider (C# in the second run, see below). It
  costs far more once a client has connected to the control itself; see "UI Automation makes every
  color expensive" below. Task 12 refused the provider, which ends both.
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
on the keyboard takes another way: `WM_KEYDOWN` (the controller looked at the view on `KeyDown`
then; it no longer does),
then `TranslateMessage` posts `WM_CHAR`, which wxWidgets' window procedure turns into `CharTyped`
(`wxWindowMSW::HandleChar`; `wxTextCtrl::OnChar` lets ordinary characters through) before passing
it to RichEdit's own typing code; RichEdit sends `EN_CHANGE`, and the controller colors. The
measurement sends `WM_CHAR` with `SendMessage` to the control's window, which goes through the same
window procedure; it leaves out the `WM_KEYDOWN`, whose handler then cost a fraction of a
millisecond when nothing new had come into view.

None of this touches line endings. The control holds a line break as one character, `\n` as
`Value` gives it, whatever the file has, and Enter inserts one break whether it arrives as
`WM_KEYDOWN` and `WM_CHAR` or as a measurement's `WM_CHAR`. A file's line endings (LF, CRLF,
mixed) are the file's: Phase 1 detects them on opening, gives the control the text with `\n`
(as the spike window already does, `ReplaceLineEndings("\n")`), shows them in the status bar,
and writes them back on saving, as the master plan says, with a command to change them. A file
with mixed line endings is converted to LF, and the user is told (the user's decision; a setting
may come later).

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
    313 ms; Task 12: 328.2 and 364.2 ms), so C++'s opening is around the budget and over it in
    most runs;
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
up to 50 ms in some runs (28 to 64 ms in both of Task 12's). And, before Task 12 refused
RichEdit's own provider, everything RichEdit does once a UI Automation client had connected to
the control.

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

Phase 1 took this option (Task 14); the numbers are in the next section.

Keystrokes in PHP, C++ and JavaScript miss for the same reason on a smaller scale: the typed line
grew to 200 characters, and tokenizing it again takes 5.5 to 12 ms at the 95th percentile (2 to
3 ms median; C#'s grammar takes 0.1 to 0.2 ms). Lines that long are rare in code, and Phase 1
can start tokenizing a long line from the state at its start only up to the caret's token, but
it isn't worth it before real files say so.

### Tokenizing after an edit only through the view (Phase 1)

Task 14 took the option above. `LineTokenizer.Apply` tokenizes at once from the changed line only
through the last line in view, stopping earlier where the state settles; the lines after it whose
state the edit changed, the margin included, keep the runs and the colors they show until the idle
time tokenizes them again, 8 ms at a time, and colors those in the margin. Lines asked for, by a
scroll, a jump or a resize, are tokenized at once, as before. To know where tokenizing again can
stop, each line keeps the state it was tokenized from as well as the one it ends in: a line is up to
date when it was tokenized from its text as it is now, in the state the line before it ends in now,
so tokenizing again after one edit or several stops where the state settles and goes on where the
next out-of-date line is. Closing a comment before the idle time has got past the view costs no more
than the view, since the lines after it start in the state they were tokenized in before it was
opened.

The measurements, on the same machine, on 2026-12-17, the published build, **with JAWS running**
throughout and NVDA not, one run. 95th percentiles of 5 `WM_CHAR` keystrokes each, with Task 1a's
two `SetStyles` runs in brackets; the view held 32 lines, so a comment tokenized 32 lines again at
once (fewer when the state settled sooner):

- **C#:** `/*` to the next `*/` 17.2 ms, missed by 1.2 ms (17.4 and 16.7); closing it 15.5 ms (7.9
  and 9.3); `/*` to the end 5.5 ms (9.9 and 8.7); closing that one 12.9 ms (529.0 and 519.5).
- **PHP:** `/*` to the next `*/` 14.0 ms (15.8 and 16.0); closing it 9.7 ms (16.6 and 15.3); `/*` to
  the end 17.8 ms, missed by 1.8 ms (19.7 and 9.8); closing that one 23.3 ms, missed by 7.3 ms (487.1
  and 410.8).
- **C++:** `/*` to the next `*/` 15.0 ms (34.9 and 32.9); closing it 3.7 ms (4.7 and 4.9); `/*` to
  the end 5.4 ms (25.0 and 9.0); closing that one 20.2 ms, missed by 4.2 ms (1,484.4 and 1,460.6).
- **JavaScript:** `/*` to the next `*/` 4.4 ms (5.2 and 5.2); closing it 4.9 ms (4.8 and 5.4); `/*`
  to the end 6.1 ms (8.6 and 8.4); closing that one 16.1 ms, missed by 0.1 ms (1,010.6 and 947.1).

Closing a comment that ran to the end of the file, which took 0.4 to 1.5 s, now takes 13 to 23 ms,
and C++'s `/*` to the next `*/` halved. What is still over 16 ms is the lines in view themselves:
tokenizing the 32 lines back to code takes 6.6 ms in C#, 10.1 ms in JavaScript and 13.4 ms in C++ at
the 95th percentile, TextMateSharp's and Oniguruma's work, and `SetStyles` 1.6 to 4.9 ms for the 59
to 171 colors that change, with RichEdit's 3 to 4 ms for the keystroke on top. Those lines can't
wait without showing wrong colors. This run's PHP numbers are high throughout, its ordinary
keystrokes too (22.1, 21.5 and 27.7 ms against Task 1a's 10 to 12 ms), with reading the text taking
3.2 ms where it takes 0.3 to 0.5 ms elsewhere: something else had the processor then, and PHP's
tokenizing for the comment cases was 4.7 ms at most. The other timings were as before: opening 155
to 181 ms, C++'s 309.8 ms (missed by 9.8 ms, as in some of the spike's runs); ordinary keystrokes 5.6
to 14.4 ms in C#, C++ and JavaScript; Page Down 60 to 81 ms at the median.

### Moving to TextMateSharp 3.0.2 (Phase 1)

Task 16a moved from TextMateSharp 2.0.5 with Oniguruma to TextMateSharp 3.0.2 with GregsEx 0.7.2
(see "Versions" above). The tokens are the same: `TokenizerCompatibilityTests` hold the four sample
blocks to the tokens 2.0.5 gave them, line by line, scopes and all, and a benchmark of 400-line
files in the four languages, tokenized line by line as `LineTokenizer` does, gave the same tokens
with both. Every bundled grammar loads and tokenizes a line in the tests.

A benchmark published with Native AOT, on the same machine, on 2026-12-17, JAWS running, outside
Punctum (TextMateSharp alone, each line a slice of the text with the state of the line before):

- **A line tokenized,** the median over 20 runs of each file: C# 169.5 µs with 2.0.5 against 5.5 µs
  with 3.0.2, C++ 858.5 against 28.3, JavaScript 207.8 against 4.7, PHP 336.4 against 5.4. The worst
  32-line stretch of each file: C# 7.9 ms against 0.2, C++ 73.1 against 1.7, JavaScript 11.5
  against 0.2, PHP 14.4 against 0.2. A whole file's first pass, the grammar just loaded: C++ 477 ms
  against 123, PHP 391 against 82.
- **Loading the C++ grammar and tokenizing its first line,** in a new registry, 8 runs each,
  alternating: 148 to 317 ms with 2.0.5, 152 to 303 ms with 3.0.2, about 190 ms at the median for
  both. 3.0.1 took about 320 ms against 130 here, since it parsed each regex again for every rule
  that used it; 3.0.2's cache (danipen/TextMateSharp#152) makes the first coloring as fast as
  2.0.5's, so the plan's background warm-up of each grammar wasn't built.

`./scripts/Measure-Coloring.ps1` on the published build (22.7 MB, 22.2 MB before), the same day,
**with JAWS running** and NVDA not, one run. The machine was busy: a Zoom call started as it ran, and
the parts TextMateSharp has nothing to do with were two to five times slower than in Task 14's run
(reading the text 1 to 6 ms where it took 0.3 to 0.5, ordinary keystrokes 13 to 26 ms at the median
where they took 5.6 to 14.4, Page Down 103 to 355 ms where it took 60 to 81), so only the tokenizing
compares. Its 95th percentiles, typed as `WM_CHAR`, with Task 14's in brackets where the run gave
them:

- **Tokenizing for `/*` to the next `*/`** (32 lines tokenized again): C# 1.2 ms, PHP 0.6 ms, C++ 6.0
  ms, JavaScript 0.1 ms; Task 14 gave the 32 lines back to code 6.6 ms in C#, 10.1 ms in JavaScript
  and 13.4 ms in C++. Closing the comment that ran to the end of the file: C# 1.1 ms, PHP 0.8 ms,
  C++ 6.8 ms, JavaScript 0.9 ms. Every keystroke's tokenizing is now under 7 ms, C++ included, and
  under 1.5 ms in the other three.
- **The keystrokes as a whole** missed the 16 ms budget in this run, 19.0 to 28.9 ms for the comment
  cases (JavaScript's `/*` to the end met it, 12.6 ms) and 23.2 to 83.3 ms for ordinary typing,
  the time going to RichEdit, `SetStyles` (2.9 to 13 ms) and reading the text, not to tokenizing.
  They say nothing against 3.0.2, and the Done-when line on `/*` and `*/` stays open until a run
  on a quiet machine.
- **Opening** to the lines in view colored: C# 153.7 ms, PHP 362.9 ms (missed by 62.9 ms), C++ 278.5
  ms (Task 14: 309.8 ms), JavaScript 99.2 ms. Tokenizing every line at once: C# 210.7 ms, PHP 146.1
  ms, C++ 533.3 ms, JavaScript 89.1 ms.

### Startup and coloring in the published build (Phase 1)

Task 29 renamed `Measure-Coloring.ps1` to `./scripts/Measure-Performance.ps1` and added startup to it:
the published executable, started until its process has a visible main window, 10 times each, with
an empty session (the budget's measure, the first run cold, just after publishing), with a session
of eight tabs and a folder to restore (five C# files, two Markdown files, a PowerShell script, the
longest about 2,900 lines: Phase 1's plan, since replaced by this document, which won't move when
the plan does), and as a second copy handing a file to the copy running, timed until
it exits and until the running window's title names the file. Each copy runs apart from the
Punctum in use (`--instance`), its temporary folder, and so its settings, session and logs, a
folder of the script's own. Coloring is measured as before, in a real `MainWindow`.

**The machine was busy.** The same machine as above, on 2026-12-18, the published build (28.4 MB),
**with JAWS running** throughout and NVDA not. A Zoom call ran, and another build (nine MSBuild
processes) ran on the machine for much of the day; the processor's load, sampled before the run,
was 30 to 50%. The parts the tokenizer has nothing to do with were slower than in Task 14's quiet
run (reading the text 0.6 to 1.1 ms at the median where it took 0.3 to 0.5, ordinary keystrokes
up to 43 ms at the median), as in Task 16a's run.

Startup, from starting the process until its window is shown (milliseconds; the first run, then
the other nine's median and slowest):

- **An empty session:** 365, then 381 and 778: the 300 ms budget missed. An earlier run the same
  day, before the change below, with the load at about 30% and no call: 439, then 241 and 300.
- **A session of eight tabs and a folder:** 719, then 805 and 930. Before the change, on the
  quieter machine: 1,197, then 1,395 and 2,260.
- **A second copy handing over a file:** it exits after 95, then 226 and 397, and the running window
  shows the file after 128, then 306 and 1,109. On the quieter machine: 58, then 59 and 65, and 72,
  then 68 and 100.

Where startup goes, from timestamps a build written for the purpose sent to the standard error
(not kept; it ran slower than the plain build, 450 to 600 ms to the window with an empty session, so
these are shares, not budgets): the runtime and the executable's loading until `Main`, 50 to 60
ms; claiming the single instance, about 10 ms; logging, the settings and the appearance, about 10
ms; prism, 7 to 14 ms; then `MainWindow`'s constructor, most of the rest: the frame 35 to 50 ms, the
grammar and theme catalogs 15 to 20 ms, the explorer pane 50 to 70 ms, the tabs 40 to 60 ms, the
menus 25 to 45 ms, the status bar about 100 ms (a status bar of seven fields created in a test,
after other controls, takes 18 to 26 ms, about 3 ms a field; the rest is the frame's first
controls), and the first editor page 160 to 230 ms, of which creating its RichEdit control 50 to 70
ms; showing the window 40 to 50 ms. None of it is one thing to defer: the window's controls are the
window.

Restoring a session cost about a quarter of a second a tab on the GUI thread (the page and its
RichEdit control 25 to 60 ms, decoding the file and making it current 20 to 35 ms, putting the
text in and coloring the view 100 to 340 ms, the first file of a language loading its grammar), and
Task 27 restored every tab before showing the window. **Task 29 shows the window once its place, its
folder and its current tab are back** (`MainWindow.RestoreAsync` with a callback, which `Program`
gives): the other tabs come back behind it, each on its tab in order (`EditorTabs.Insert`), never
made current nor given the focus (`EditorPage.ShowText` with `takeFocus` false), and once the
window is shown its current tab is the user's: nothing selects the restored one again. A current tab
that can't come back restores every tab first, as before. The folder stays before the window: the
tabs of files in it are read and saved through its workspace. Not deferred: prism (7 to 14 ms), and
the grammars, whose warm-up Task 16a found unneeded with TextMateSharp 3.0.2.

Coloring, the 95th percentiles of keystrokes typed as `WM_CHAR`, in milliseconds: typing near the
start, in the middle, near the end; `/*` to the next `*/` and closing it; `/*` to the end of the
file and closing it:

- **C#:** 13.3, 13.3, 13.6; 9.9, 10.6; 10.2, 11.0: every budget met. Opening 258.1 ms.
- **PHP:** 23.3, 20.4, 20.1; 22.8, 21.8; 16.3, 17.2. Opening 151.3 ms.
- **C++:** 16.3, 33.9, 40.0; 18.9, 20.0; 16.6, 11.4. Opening 301.1 ms, missed by 1.1 ms.
- **JavaScript:** 15.4, 70.0, 74.4; 13.3, 13.1; 47.9, 44.4. Opening 72.7 ms.

The tokenizing in every comment case was 4.0 ms or less at the 95th percentile (C++'s `/*` the
most), and `SetStyles` 2.5 to 9.6 ms; the misses are RichEdit's, `SetStyles`' and the busy machine's,
as in Task 16a's run, and C# met every budget in the same run.

**The Done-when line stays open:** on this busy machine the window missed 300 ms with an empty
session (381 ms at the median) and some keystrokes missed 16 ms. The quieter run before met the
empty session's median (241 ms) but not its cold first run (439 ms). A run on a quiet machine
decides it.

#### On a quiet machine, before the pull request

Measured on 19 December 2026 with `./scripts/Measure-Performance.ps1` on the published build
(28.5 MB), with JAWS running and NVDA not, nothing else building, on the same i7-1270P, processor
load mostly between 1 and 40% from OneDrive and audio:

- **Startup, the window shown:** with an empty session, warm starts had a median of 238 to 248 ms
  over two runs (13 starts), within the 300 ms budget; the first, cold start took 314 and 419 ms. The
  user's decision: the budget is about the usual, warm start, so it counts as met; the cold start's
  extra time is Windows loading the executable from disk. With a session of 8 tabs and a folder, the
  window showed in 525 to 755 ms (median about 600), once its current tab was back. A second copy
  handing over a file exited in 43 to 73 ms, and the running window showed the file 52 to 138 ms
  after the second copy started.
- **Coloring, keystrokes typed as `WM_CHAR`, 95th percentile:** typing `/*` near the top and closing
  it with `*/`, to the next `*/` and to the end of the file, took 4.6 to 9.1 ms in C#, PHP, C++ and
  JavaScript, within the 16 ms budget; ordinary typing near the start, the middle and the end took 8.2
  to 12.1 ms. Tokenizing was 2.5 ms or less in every case; the rest was reading the text and
  `SetStyles`.
- **Opening a 5,000-line file to the lines in view colored:** C# 47.9 ms, JavaScript 64.4 ms, C++ 117.7
  ms, PHP 145.1 ms, within the 300 ms budget.

### UI Automation makes every color expensive

(This was with RichEdit's own UI Automation provider. Task 12 refused it, so a client can no
longer reach it and one color costs about 5 µs whatever is running; see "Refusing RichEdit's own
UI Automation provider".)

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

What it cost a user, with the provider: opening a file, about a second for the lines in view; each
Page Down, 150 to 370 ms; each keystroke, 2 to 3 ms more; a `/*`, 40 to 100 ms. The controller
already sets only colors that differ (`ShownColorTracker`), which is what keeps typing usable even
so.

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
  with, at Task 11, UI Automation's cost of the events it raised while JAWS listened;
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
calls are RichEdit's, and they dominate everything; that was before Task 12 refused RichEdit's
own provider.

**A C++ comparison spike** (TOM from C++, tree-sitter's C API for tokenizing) **isn't worth
doing**: it would be unlikely to change any decision.

- RichEdit's share, the largest, is the same from C++: the same control does the same work.
  UI Automation's cost per color would have been the same too; with the provider refused, it's
  gone.
- .NET's own share is about 1 ms of a keystroke. Reading the whole text could be avoided in C# as
  well, by reading only around the change.
- The misses are algorithmic, not .NET's: tokenizing every line a comment changed at once (fixed
  by tokenizing through the view only, above), and a grammar's first use. A tree-sitter parse is
  incremental, which would make closing a long comment cheap whatever the language; but
  tree-sitter's C API can be called from C# just as from C++, so it doesn't need a C++ spike, and
  TextMate works (below).
- The only open question a C++ spike would answer, how much of the 2 to 3 ms of tokenizing is
  TextMateSharp's managed code rather than Oniguruma, a profiler on the C# build answers too.

### Moving the caret with a screen reader

After the spike, the user heard about 30 ms between an arrow key and JAWS speaking, in the spike
window and in a plain test window alike, against a wish for under 10 ms. A scratch program timed
the arrow keys from the key to the caret's `EVENT_OBJECT_LOCATIONCHANGE`, with JAWS running, 100
Right and 100 Left presses for each kind of control, through `SendInput`:

- **the time to move the caret is about 5 to 6 ms, whatever the control:** a plain `Edit` control
  4.6 ms median, `RichEdit20W` 4.8 to 5.5 ms, `RICHEDIT50W` 5.7 to 6.0 ms, with its own UI
  Automation provider or with it refused, and with or without a UI Automation client listening;
  the 95th percentile is 7 to 8.8 ms;
- **wxWidgets adds under 0.1 ms** (0.03 to 0.06 ms from the queue to the control, 0.01 ms to a C#
  `KeyDown` handler), and a `RICHEDIT50W` created without wxWidgets is no faster;
- **`ColoringController` adds nothing measurable** (5.8 against 5.7 ms);
- **most of those 5 to 6 ms seem to be JAWS's own in-process work:** its low-level keyboard hook
  takes 1.2 to 2 ms before the key reaches the queue, and handling `WM_KEYDOWN` takes about 3 ms
  in every control while JAWS's hook DLLs run on the GUI thread and query the caret. That can't
  be proved without stopping JAWS, which isn't done on this machine.

So the rest of the 30 ms, about 25 ms, comes after the caret has moved: JAWS's handling, the
synthesizer and the audio output. No change in the editor gets under 10 ms; the most a control
choice saves is about a millisecond. Phase 1 should still keep the per-key path this cheap.

RichEdit (both classes) destroys and recreates its caret on every arrow press: seven caret
WinEvents per press, each of which every in-process hook sees.

A second run timed each press against the caret's column, along a 300-character line, with
wrapping off as in the spike:

- **nothing grows with the column**, in the app or in the time until JAWS starts speaking (55 to
  82 ms with presses 800 ms apart, near the start of the line and near its end alike);
- **RichEdit steps at the window's right edge**, about column 143 at 800 pixels: from there it
  scrolls sideways one character per press and repaints the view while handling the key, about
  156 repaints along the line, and its key handling goes from about 3.3 to 6.5 ms. The plain
  `Edit` control scrolls in large jumps, 4 repaints for the whole line. It is RichEdit's own work
  (posted keys, which JAWS's keyboard hook doesn't see, do the same). A subclass that scrolls a
  third of the width ahead of the caret, as `Edit` does, removed the step: 4 repaints, key
  handling flat at about 3 ms. None of `TO_SIMPLELINEBREAK`, `SES_DRAFTMODE`, `SES_NOIME`, plain
  text mode or a fixed-pitch font changed it, and wrapping removes it. **For Phase 1:** scroll
  sideways by thirds, which also spares JAWS's screen model a repaint per key;
- **JAWS sometimes holds a key for about 270 ms, in RichEdit only:** for stretches of about ten
  minutes, about every other press driven through JAWS's own character scripts was held 260 to
  295 ms before reaching the control, while the app and JAWS were both nearly idle. It hit every
  RichEdit variant (its own provider, the provider refused, without wxWidgets, every option
  tried), never the plain `Edit` control or Scintilla, didn't depend on the column, and in other
  stretches didn't happen at all. It is inside JAWS, and likely why `Edit` sounds faster than
  RichEdit; it is worth reporting to Freedom Scientific with these numbers;
- **Scintilla is fast, and JAWS couldn't follow it:** wxWidgets' `StyledTextCtrl` (window class
  `Scintilla`) moved the caret in 2 to 4 ms, flat, but JAWS stayed on its first line (see
  "Scintilla and JAWS" below for why, and the fix).
- **NVDA is fast in every editor, Scintilla included,** by the user's ear. The 30 ms the user
  hears is JAWS's, so the spike stops chasing milliseconds in the editor; a report to Vispero is
  drafted with the numbers above.

**For Phase 1:** wxWidgets sends an `Idle` event after every message that comes from another
process, so while a UI Automation client listens, `ColoringController.OnIdle` ran about 12 times
per arrow press, reading the selection and the view each time. It is cheap, but the idle check
should return at once when neither the selection nor the first visible line has changed.

### Scintilla and JAWS

Investigated after the spike, since Scintilla is a fallback (number 5 below), in wxWidgets' `stc`
sample built from source, with a log of every call JAWS made into the control:

- **JAWS reads Scintilla through its own module,** `FSDomNodeScintilla.DLL`, loaded into the
  application, which calls the control's direct function (`SCI_GETDIRECTFUNCTION`), not through
  window messages or MSAA. It keeps its own idea of the caret and refreshes it only from the
  `SCN_*` notifications native Scintilla sends its parent window as `WM_NOTIFY`. wxWidgets' port
  turned those into wxWidgets events only, so JAWS read line 0 on every key, speech and braille
  alike, while the caret moved. Sending `WM_NOTIFY` to the parent, as native Scintilla does, fixes
  it: arrows, Insert+Up and braille follow the caret, confirmed by ear
  (<https://github.com/wxWidgets/wxWidgets/pull/27513>).
- **Alt didn't reach the menu bar** from wxWidgets' Scintilla: it reported Alt pressed alone as
  handled, so Windows never saw it (<https://github.com/wxWidgets/wxWidgets/pull/27512>, confirmed
  by ear).
- **The edit messages** (`EM_GETSEL` and the rest, and `WM_GETTEXT`), which native Scintilla answers
  and wxWidgets' didn't, turned out not to matter to JAWS; making wxWidgets' Scintilla answer them
  is parity only (<https://github.com/wxWidgets/wxWidgets/pull/27505>).
- **Say All still stops after about two lines,** and every other press reads nothing, even with
  `WM_NOTIFY`. No call fails and every answer is right; answering the edit messages, sending
  `SCEN_CHANGE` and the focus commands, and passing on only real edits in `SCN_MODIFIED` changed
  nothing. Finding it would need the same log around native Scintilla to compare; it's in the
  Vispero report meanwhile.
- **JAWS names the configuration after the module that owns the windows,** which in a
  framework-dependent WxKit application is `wxkitnative.dll`, so all of them share one JAWS
  configuration (<https://github.com/trypsynth/wxkit/issues/33>). A Native AOT build such as
  Punctum's should get its own name.

So Scintilla becomes a workable fallback for JAWS users once wxWidgets takes #27513 and #27512 (or
WxKit carries them), Say All aside.

## Refusing RichEdit's own UI Automation provider

Tasks 7 and 11 traced both of coloring's failures to RichEdit's own UI Automation provider: it
raises a text change and a value change for every color set, and once a UI Automation client has
asked for it, every color costs 0.6 to 5 ms instead of about 5 µs. So the spike window refuses
it.

### How

`UiaProviderBlocker` subclasses the editor's window with `SetWindowSubclass` (comctl32, through
`LibraryImport`; the subclass procedure is a static `UnmanagedCallersOnly` method, so it works
under Native AOT, which the smoke run checks) and answers `WM_GETOBJECT` (0x003D, `WinUser.h`)
whose `lParam` is `UiaRootObjectId` (-25, `UIAutomationCoreApi.h`) with 0. Only the low 32 bits
of `lParam` are compared, since on 64-bit Windows the object ID may come with the sign extended
or not. Every other message goes on to the control, `WM_GETOBJECT` for `OBJID_CLIENT` (-4)
included, so MSAA is untouched. A window that answers 0 has no provider of its own, and UI
Automation reads it through its own proxies instead. The subclass removes itself on
`WM_NCDESTROY`, as comctl32 asks, and `Dispose` takes it away earlier, handing the provider
out again to clients that ask from then on. The spike window refuses the provider right after
creating the editor, before anything can ask for it: a provider already handed out stays in use
by the client that has it.

It would be worth offering in WxKit as an opt-in for `TextCtrl` on Windows, documented with its
cost: any WxKit application that formats a RichEdit control heavily, or is used with JAWS, pays
RichEdit's provider's cost per format change, and the fix is a few lines of window subclass that
every such application would otherwise copy. It must stay opt-in, since UI Automation clients
such as Narrator lose text change events with it (below).

### What a UI Automation client sees

Read from another process through the native client, `IUIAutomation` (`CUIAutomation8`, the
client Narrator uses), with a 520-line C# file open in the Debug build:

- **With RichEdit's own provider:** the provider is msftedit's ("Unidentified Provider
  (unmanaged:msftedit.DLL)"); a document named "RichEdit Control", with the Value pattern (the
  whole text, 21,538 characters), Scroll, Text, Text2 and LegacyIAccessible (role document). Typing
  a character raised 2 text changes; typing `/*` at the start of a line, 85, and closing it with
  `*/`, 312: coloring's.
- **With the provider refused:** UI Automation's own "Microsoft: RichEdit Proxy
  (unmanaged:UIAutomationCore.DLL)". Still a document, with no name (the editor has no label; the
  MSAA name is empty too; a spike shortcut, see below), and still the Value, Scroll, Text, Text2 and
  LegacyIAccessible patterns (role editable text). The Text pattern gives the whole document and the
  line at the caret, as before. But the Value pattern gives only the first 4,095 characters, and
  **typing raises no text change and no value change**: only a text selection change, as the caret
  moves. `/*` and `*/` raised nothing but those either.

The managed client the tests use (`System.Windows.Automation`, in the app's own process, with its
own client-side proxies) sees much the same: a document with the Text pattern (the whole
document) and Scroll, no Value pattern; its name is the whole text, which is the managed proxy's
doing. It hears nothing of typing: in the review of the spike, a test waiting for a text
selection change after a written character got none in 10 seconds. So with the provider refused,
the UI Automation half of the silence tests can't hear anything either way; that coloring raises
no UI Automation event then rests on the native client's run above (and the diagnostic below),
and on the manual Narrator check.

The editor has no accessible name, on either channel, though CLAUDE.md wants every input control
named: it fills the frame, with no label before it. This is a spike shortcut, and the Phase 1
editor gets a name. wxWidgets' `SetAccessibleName` won't do: tried in the review of the spike, it
replaces RichEdit's MSAA object, whose role then reads as a client area rather than editable text
(reported as wxWidgets/wxWidgets#27501).
MSAA's Dynamic Annotation (`IAccPropServices::SetHwndPropStr` with `PROPID_ACC_NAME`) names the
window without replacing anything, and UI Automation's proxy reads the MSAA name; not tried yet.

So the proxy gives a UI Automation client less than RichEdit's own provider: no notice that the
text changed, and a Value pattern cut at 4,095 characters. That costs a screen reader built on UI
Automation, Narrator first: it reads the text through the Text pattern as before, and echoes
typing from the keyboard, but it hears nothing of text that changes without a keystroke of its
own (an edit the app makes, an undo), and anything that reads the Value pattern gets a truncated
text. Other UI Automation clients, not only screen readers (Voice Access, for one), may lose the
text-change notices too. MSAA, which JAWS and NVDA read RichEdit through with TOM, is unchanged
(below). But JAWS was seen asking for RichEdit's own provider when the window took the focus
(Task 11, and the diagnostic below), so it may use it, for the echo of typing or for text changed
by an undo, which the proxy doesn't report. The manual check settled it: JAWS and NVDA still echo
typing and Backspace, but none of the three screen readers says what an undo put back, and
Narrator doesn't read Backspace (see "JAWS and NVDA").

### Coloring is silent

The silence tests now run against the spike window with the provider refused, a UI Automation
client listening throughout, and pass: coloring 100 lines (514 runs) and `SetDefaultColor` raise
no UI Automation event and no WinEvent a screen reader announces. They aren't skipped any more.
The control tests prove the recorders still hear: with the provider refused, typing is heard on
MSAA as the caret's `EVENT_OBJECT_LOCATIONCHANGE` and an `EVENT_OBJECT_TEXTSELECTIONCHANGED` (the
managed UI Automation client hears nothing then, see above); with
RichEdit's own provider handed back for the test (`Dispose`), typing is heard as a UI Automation
text change and a passed-on `EVENT_OBJECT_VALUECHANGE`, and the very coloring the silence test
does is heard on both channels (`ApplyIsHeardWithRichEditsOwnProvider`), so it's the refusal that
makes the difference. The fixture turns the spike window's own coloring off before it puts the
text in: until the review of the spike it didn't, and the window's controller took the first
typed character for the whole text inserted and colored the view while those control tests
listened. With it off they still pass, so typing alone is heard.

In a diagnostic (Debug, kept out of the repository), the same 514 runs with a UI Automation
client subscribed: with RichEdit's own provider, 893 to 1,028 UI Automation text changes and as
many value changes, 1,028 passed-on `EVENT_OBJECT_VALUECHANGE` and 514 each of `0x011E`, `0x011F`
and `0x0120`; with the provider refused, none of them.

One thing stays, since it's RichEdit's own and not UI Automation's: on the focused control each
`Apply` or `SetDefaultColor` that changes a color still recreates the caret (`EVENT_OBJECT_HIDE`,
`EVENT_OBJECT_DESTROY`, `EVENT_OBJECT_CREATE`, `EVENT_OBJECT_SHOW`, with `OBJID_CARET`), once per
call whatever the number of runs. The tests don't count these as announced; the manual check
says whether a screen reader reacts.

### What one color costs

The diagnostic colored 514 and then 549 runs in a fresh spike window each time, after
`AutomationElement.FromHandle` on the editor, as Task 11's did (two rounds each way, JAWS running):

- RichEdit's own provider: 514 runs 297 to 400 ms, 0.6 to 0.8 ms a run; 549 runs 336 to 498 ms;
- provider refused: 514 runs 2.3 to 3.2 ms, 4.5 to 6.3 µs a run; 549 runs 1.7 to 1.9 ms, the same
  as with no client at all (2.7 to 3.7 ms before the client).

In the first round with RichEdit's own provider, the 549 runs took 420 ms already before the
diagnostic's own client asked for anything: JAWS had reached the provider when the window took
the focus, as Task 11 suspected. With the provider refused, it can't.

### The measurements, before and after

Three runs of `./scripts/Measure-Coloring.ps1` on the published build, on the same machine as
Task 11's, with JAWS running throughout (not stopped) and NVDA not running. "Before" had
RichEdit's own provider handed back by a temporary switch, kept out of the repository; the first
"after" ran the same executable without the switch, and the second is the script run as
committed, publishing included. Task 11's second run is beside them, because in it JAWS had
reached the provider for C#. Keystrokes are typed as `WM_CHAR`, 95th percentile at the start,
middle and end; comments are `/*` to the next `*/` and closing it, then closing one that ran to
the end of the file; Page Down is median and 95th percentile.

- **C#:**
  - Task 11, JAWS on the provider: open 1,418.8 ms (TOM 1,167.5 ms); keystrokes 16.0, 14.9 and
    11.5 ms; comment 55.9 and 104.7 ms, to the end 2,791.6 ms; Page Down 256.5 and 369.1 ms
    (TOM 163.2 ms for 85 runs);
  - before: open 76.4 ms (TOM 3.2 ms); keystrokes 9.5, 6.7 and 7.6 ms; comment 24.7 and 7.7 ms,
    to the end 742.0 ms; Page Down 54.1 and 65.5 ms (TOM 0.2 ms);
  - after: open 75.3 and 100.8 ms (TOM 3.3 and 5.7 ms); keystrokes 9.6, 9.1 and 7.8 ms, and
    15.2, 10.9 and 7.5 ms; comment 21.7 and 9.3 ms, and 23.1 and 8.2 ms, to the end 561.3 and
    752.5 ms; Page Down 67.9 and 79.8 ms, and 67.6 and 83.8 ms (TOM 0.2 ms).
- **PHP:**
  - Task 11: open 146.5 ms; keystrokes 11.4, 11.7 and 12.1 ms; comment 37.0 and 32.4 ms, to the
    end 447.6 ms; Page Down 52.7 and 76.0 ms;
  - before: open 169.2 ms; keystrokes 16.7, 17.8 and 16.1 ms; comment 18.9 and 30.6 ms, to the
    end 580.3 ms; Page Down 39.9 and 68.0 ms;
  - after: open 145.1 and 193.6 ms; keystrokes 17.6, 14.9 and 15.3 ms, and 18.6, 16.8 and
    14.3 ms; comment 18.9 and 21.8 ms, and 23.2 and 23.9 ms, to the end 608.0 and 557.9 ms; Page
    Down 61.5 and 118.2 ms, and 50.8 and 63.8 ms.
- **C++:**
  - Task 11: open 265.0 ms; keystrokes 13.5, 14.0 and 18.2 ms; comment 38.4 and 5.3 ms, to the
    end 1,646.5 ms; Page Down 51.2 and 71.7 ms;
  - before: open 336.3 ms; keystrokes 17.8, 21.1 and 21.9 ms; comment 60.6 and 10.5 ms, to the
    end 2,210.5 ms; Page Down 49.9 and 86.4 ms;
  - after: open 364.2 and 328.2 ms; keystrokes 23.5, 22.5 and 21.2 ms, and 15.5, 17.4 and
    15.6 ms; comment 51.2 and 6.6 ms, and 52.1 and 7.9 ms, to the end 2,112.3 and 2,095.1 ms;
    Page Down 97.8 and 146.4 ms, and 54.5 and 76.9 ms.
- **JavaScript:**
  - Task 11: open 139.0 ms; keystrokes 12.6, 20.8 and 16.5 ms; comment 6.7 and 5.9 ms, to the
    end 1,408.9 ms; Page Down 61.7 and 82.0 ms;
  - before: open 155.0 ms; keystrokes 16.1, 15.7 and 17.0 ms; comment 7.6 and 7.8 ms, to the end
    1,288.4 ms; Page Down 61.7 and 123.6 ms;
  - after: open 188.7 and 202.9 ms; keystrokes 15.3, 15.3 and 18.3 ms, and 17.7, 14.5 and
    18.6 ms; comment 5.8 and 4.9 ms, and 6.1 and 5.3 ms, to the end 1,371.4 and 1,391.6 ms; Page
    Down 87.1 and 120.2 ms, and 72.0 and 87.0 ms.

In none of this task's runs did JAWS reach RichEdit's own provider, the "before" run included:
the TOM calls took 2.4 to 6.3 ms of opening and 0.2 to 0.3 ms of a Page Down's 56 to 85 runs in
every language and every run, as without any client. So before and after agree within the noise
between runs, which this session was larger than Task 11's (its keystrokes were slower in
"before" too). Whether JAWS reaches the provider depends on what it does when the window takes
the focus, which the measurements can't force; what refusing the provider changes is the case
Task 11's C# sample and the diagnostic's first round hit, which it makes impossible: there, one
color cost 0.6 to 0.8 ms, the opening 1.4 s and each Page Down 256 ms. The budgets missed are
the ones Task 11 found, none of them the provider's: keystrokes on the 200-character line in PHP,
C++ and JavaScript (14 to 23.5 ms at the 95th percentile here), the comment cases, and C++'s
opening (328 to 364 ms here).

### MSAA is unchanged

`WM_GETOBJECT` for `OBJID_CLIENT` still reaches RichEdit, so MSAA reports the editor exactly as
before, with the provider refused or not (`UiaProviderBlockerTests`, and the diagnostic both
ways): role editable text (`ROLE_SYSTEM_TEXT`), no name (the spike window's editor has none yet,
see above), the text as its value, focusable; the caret object (`OBJID_CARET`, role caret); and
typing still raises the caret's location change and a text selection change. `AccessibilityInfo`
reports the role text, as before.

## Verdict

### Native AOT: kept

The published build is one `punctum.exe` of 15.7 MB with only its `.pdb` beside it, published
with no trim, AOT or linker warning and nothing suppressed (Task 3). Its smoke run, from a folder
holding only the executable, tokenizes with TextMateSharp, shows a real window, colors it through
TOM with the COM source generator's wrappers, and reads a keyword's color back (Task 9). The
measurements ran in it. The window showed in 61 to 78 ms warm at Task 3, before it had menus,
themes and a controller; not measured since. Native AOT stays; the single-file fallback isn't
needed.

### TextMate or tree-sitter: TextMate

TextMateSharp 2.0.5 with VS Code's grammars and themes works, under the JIT and under Native AOT,
and gives VS Code's colors (Task 5). It's fast enough line by line: 0.1 to 3 ms for a typed
character's line at the median. Tokenizing a whole 5,000-line file takes 0.6 to 1.9 s, so it's
done in steps while idle (Task 8), and the misses above come from tokenizing too much at once
after an edit, which the controller can stop doing, and from re-tokenizing very long lines (see
"Typing /* and the option for Phase 1"). Coloring stays on TextMate; tree-sitter isn't
needed. Kotlin needs a grammar from elsewhere (see "Grammars and themes").

### RichEdit or Scintilla: RichEdit, with its own UI Automation provider refused

- **Clean:** coloring through TOM leaves the text, the selection, the insertion point, the undo
  history and the modified flag as they were, and raises no `TextChanged` (Tasks 6 and 7, with
  tests that fail when the protections are taken out).
- **Silent, with RichEdit's own UI Automation provider refused** (Task 12): coloring raises no UI
  Automation event and no WinEvent a screen reader announces, and the silence tests pass. With
  the provider, every color set raised one or two UI Automation text changes and as many value
  changes, passed on as WinEvents too (Task 7), and nothing in TOM or the event mask stopped them;
  refusing the provider does. What stays is RichEdit's own: a focused control's caret is
  recreated once per `Apply`.
- **Fast, with JAWS running:** with the provider refused, a UI Automation client can no longer
  make colors expensive: a color costs about 5 µs after a client has reached the editor, against
  0.6 to 0.8 ms with RichEdit's own provider. In this task's measurements, with JAWS running, the
  TOM calls took 2.4 to 6.3 ms of opening and 0.2 to 0.3 ms of a Page Down in every language; the
  budgets missed are the ones Task 11 found (keystrokes on a long line, the comment cases, C++'s
  opening), none of them the provider's.
- **What the refusal costs:** UI Automation clients read the editor through UI Automation's
  RichEdit proxy, which raises no text change or value change for typing and cuts the Value
  pattern at 4,095 characters; the Text pattern is whole. That's Narrator's loss, and that of
  any other UI Automation client, screen reader or not (Voice Access, for one). MSAA, which JAWS
  and NVDA read RichEdit through with TOM, is unchanged; but JAWS was seen asking for RichEdit's
  own provider. The manual check answered it: JAWS and NVDA echo typing and Backspace, but none of
  them says what an undo put back, and Narrator doesn't read Backspace (see "JAWS and NVDA").

So with the provider refused, RichEdit passes on cleanness, on silence but for the caret, and on
speed but for misses that are the tokenizer's, not RichEdit's: the comment cases, which the
controller is to fix; keystrokes on a 200-character line in PHP, C++ and JavaScript, up to 7.5 ms
over; and C++'s first opening, 28 to 64 ms over (the grammar's first use). The manual check
then passed on everything but reading an undo back (see "JAWS and NVDA"), and the user chose
RichEdit with its own provider refused.

### The fallbacks, in order

Task 12 put a new first option before Task 11's list, and changed what the others would take:

1. **RichEdit with its own UI Automation provider refused**, as the spike window has it now, if
   JAWS and NVDA read the editor normally, neither reacts to the caret's recreation, and Narrator
   still reads it well enough. It takes nothing more than Phase 1's controller fix for comments,
   and `UiaProviderBlocker` on the editor.
2. **RichEdit with the provider refused, and screen reader scripts** for the caret, if a screen
   reader reacts to its recreation (reading the line again after each coloring): JAWS scripts and
   an NVDA app module (an add-on) for `punctum.exe` that ignore, on the editor's window, the
   caret's `EVENT_OBJECT_HIDE`, `EVENT_OBJECT_DESTROY`, `EVENT_OBJECT_CREATE` and
   `EVENT_OBJECT_SHOW` (`OBJID_CARET`) that come once per coloring while the caret stays where it
   was. The risk is the same as before: a real caret change looks the same, so the app would have
   to say when it colors. No UI Automation event needs filtering any more.
3. **Coloring delayed until typing pauses:** color only the keystroke's own run at once, and the
   rest once no key has been pressed for a moment (some 300 to 500 ms), so the caret's
   recreation never lands between a keystroke and its echo. With the provider refused, the
   deferred coloring of the view costs what Page Down's coloring does, under a millisecond for the
   TOM calls, plus tokenizing (with Phase 1's fix for comments), so it no longer needs splitting
   into steps. Sighted users see new colors a moment late.
4. **RichEdit with its own provider**, if refusing it costs too much (Narrator can't work without
   text changes, or a screen reader needs the provider): then Task 11's list applies as it was,
   the provider's events to filter and its cost per color to live with. Its second option, kept
   here:

   **RichEdit with screen reader scripts:** JAWS scripts and an NVDA app module (an add-on) for
   `punctum.exe` that drop the events coloring raises on the editor's window. From Task 7's counts,
   they must filter, per color set: on UI Automation, `TextPattern.TextChangedEvent` (20015) and
   property changes of `ValuePattern.ValueProperty` (30045), one or two of each; on WinEvents, the
   two `EVENT_OBJECT_VALUECHANGE` and the one each of `0x011E`, `0x011F` and `0x0120` that UI
   Automation passes on; and, per `Apply` on the focused editor, the caret's `EVENT_OBJECT_HIDE`,
   `EVENT_OBJECT_DESTROY`, `EVENT_OBJECT_CREATE`, `EVENT_OBJECT_SHOW`, `EVENT_OBJECT_HIDE` and
   `EVENT_OBJECT_SHOW` (`OBJID_CARET`). Typing raises the same text and value changes, so the
   scripts must tell coloring's from typing's: the app would have to say when it colors (a window
   property or a message the scripts read), or the scripts drop changes that leave the text and the
   caret as they were. The caret recreation is the risk: it's what a real caret change looks like
   too, so filtering it may hide one the user needs (the focus coming back to the editor), and
   leaving it may make a screen reader read the line again after each coloring. Scripts also have to
   be installed, kept working across JAWS and NVDA versions, and do nothing for Narrator. They don't
   help with UI Automation's cost per color.
5. **Scintilla**, WxKit's `StyledTextCtrl`: styling in Scintilla is the control's own drawing and
   raises no accessibility events, and costs no UI Automation round trips. It has screen reader
   work of its own: how JAWS and NVDA read wxWidgets' Scintilla (Notepad++ is the editor screen
   reader users know built on it), its caret and selection, Say All, and Insert+F. After the
   spike, JAWS follows it once wxWidgets sends `WM_NOTIFY` (see "Scintilla and JAWS"); Say All
   still stops early.
6. **Coloring off, as a setting**, the last resort: the editor stays plain RichEdit, silent. It
   breaks collaboration between blind and sighted people reading the same code, which is why
   coloring is in v1 at all.

## JAWS and NVDA

The manual check, by the user, decides the rest of the RichEdit or Scintilla verdict. Run it on
the published build (`./scripts/Test-Publish.ps1`, then `artifacts/publish/punctum.exe`), with a
5,000-line C# file open through File, Open (Ctrl+O); any C# file of a few thousand lines will do.
Run each step with JAWS, then with NVDA, and write down what each said. The build refuses
RichEdit's own UI Automation provider (see "Refusing RichEdit's own UI Automation provider"), so
every step also checks that JAWS and NVDA read the editor normally without it; the last step
checks Narrator, which reads through UI Automation and so loses the most.

- **Coloring time with the screen reader running.** After opening the file, read the status bar
  (JAWS Insert+Page Down, NVDA Insert+End): "Line 1 of N. Light+, colored in N ms." Then switch the
  theme (View, Dark Theme, Ctrl+Shift+D) and read it again: "Line 1 of N. Dark+, colored in N ms."
  Under 300 ms means coloring
  runs at full speed. With the provider refused it should always be; around a second or more would
  mean something still reaches RichEdit's own provider, and every color costs a millisecond or more
  (see "UI Automation makes every color expensive"). Note both times.
  - JAWS: under 5 ms in both themes.
  - NVDA: under 5 ms in both themes.
- **Arrowing through colored lines.** Arrow up and down through colored lines: each line reads
  normally, with no extra speech.
  - JAWS: OK.
  - NVDA: OK.
- **Typing while coloring runs.** Type inside a line, then open a `/*` comment at the start of a
  line near the top and close it with `*/` at the end of that line: no stray announcements while
  coloring runs, and the caret and the selection stay where they were.
  - JAWS: OK.
  - NVDA: OK.
- **Page Down.** Press Page Down several times quickly: nothing stutters or repeats.
  - JAWS: OK.
  - NVDA: OK.
- **Say All.** JAWS Say All (Insert+Down Arrow) through a screen of colored code, and NVDA Say
  All (Insert+Down Arrow) the same way: it reads through without stopping or starting over.
  - JAWS: OK in the RichEdit editor. (In wxWidgets' Scintilla, tested separately, Say All stops
    after about two lines; see "Scintilla and JAWS" above.)
  - NVDA: OK.
- **Colors reported.** JAWS Insert+F on a keyword and on a comment, and NVDA Insert+F the same:
  the color reported matches the theme. In Light+, a keyword such as `class` or `int` is blue
  (`#0000FF`), one such as `if` or `return` purple (`#AF00DB`), and a comment green (`#008000`);
  in Dark+ (View, Dark Theme, Ctrl+Shift+D), a comment is `#6A9955`.
  - JAWS: OK.
  - NVDA: OK.
- **Undo.** Type a few characters, then press Ctrl+Z: only the typing is undone, never a color.
  - JAWS: yes, only the typing is undone.
  - NVDA: yes.
- **Typing echo and undo without RichEdit's own provider.** JAWS was seen asking for RichEdit's
  own UI Automation provider, which this build refuses. Type a word and delete its last letter
  with Backspace: each character typed and the one deleted is echoed. Then press Ctrl+Z: the
  screen reader says what the undo put back, as it does in Notepad.
  - JAWS: typing and Backspace are echoed; Ctrl+Z doesn't say what it put back.
  - NVDA: the same.
- **The caret after coloring.** Rest on a line, then type `/*` at the start of a line above it in
  view and close it with `*/`: the screen reader doesn't read the current line again by itself
  when coloring recreates the caret.
  - JAWS: OK.
  - NVDA: OK.
- **Narrator.** With JAWS and NVDA closed, start Narrator (Ctrl+Windows+Enter) and open the same
  file: the editor is announced as a document; arrowing reads each line; typing echoes the
  characters; Say All (Narrator+Down Arrow) reads through; nothing stray is spoken while coloring
  runs. Write down anything missing compared with Notepad, such as text that changes without a
  keystroke not being read (Ctrl+Z).
  - Narrator: Backspace isn't read, and neither is what Ctrl+Z put back. Both are what UI
    Automation's RichEdit proxy costs: it raises no text change for edits (see "What a UI
    Automation client sees").

Decision, once the results are in (RichEdit with its own UI Automation provider refused, the same
with screen reader scripts for the caret, delayed coloring, RichEdit with its own provider,
Scintilla, or coloring off as a setting; see the verdict): **RichEdit with its own UI Automation
provider refused**, the first fallback, chosen by the user after the check.

What the check leaves for Phase 1:

- **Undo isn't read back.** JAWS, NVDA and Narrator don't say what Ctrl+Z put back, and Narrator
  doesn't read Backspace either: UI Automation's proxy raises no text change for an edit. Punctum
  knows each change (`TextChangeTracker`), so it can announce an undo or a redo itself through its
  announcer, as the master plan's `IAnnouncer` allows, taking care not to double what a screen
  reader already says (JAWS and NVDA echo Backspace themselves).
- **The caret's recreation per coloring** wasn't heard by either screen reader, so the second
  fallback's scripts aren't needed.

## What Phase 1 did with what the spike left

Each gap this document left for Phase 1, and where it went (`docs/plans/completed/002-local-editor-core.md`
has the details of each task):

- **Coloring through WxKit** (Task 1a): `TextColorizer` over `TextCtrl.SetStyles`, which does in
  WxKit's native shim what `TomColorizer` did; see "Coloring through WxKit's SetStyles (Phase 1)".
- **The editor's name** (Task 8): `AccessibleNamer` names the editor after its document through
  Dynamic Annotation, which keeps its MSAA role editable text, and UI Automation's proxy reads the
  name. The fix in wxWidgets' `SetAccessibleName` (wxWidgets/wxWidgets#27563, carried by
  trypsynth/wxkit#45) removes it once a WxKit release has it.
- **Soft line breaks and word wrap** (Tasks 8 and 12): see "Soft line breaks". Every line the user
  sees comes from `LineMap`.
- **Each keystroke cheap** (Task 13): `SidewaysScroller` scrolls by a third of the width, as the
  plain Edit control does, and the controller's idle check returns at once when neither the
  selection nor the view moved.
- **Typing /\*** (Task 14): an edit tokenizes at once only through the view; see "Tokenizing after
  an edit only through the view (Phase 1)".
- **Plain-text drops** (Task 15): `RichEditOleCallback` takes only plain text, and every paste was
  plain since the spike.
- **Undo read back** (Task 16): `UndoAnnouncer` says what an undo or a redo changed, through the
  announcer, which speaks only through a screen reader, or the live region when prism finds none
  (Narrator alone).
- **Kotlin** (Task 20): its grammar, from fwcd's VS Code extension, and other languages
  TextMateSharp doesn't bundle; see "Function and method declaration scopes".
- **Tokenizing speed** (Task 16a): TextMateSharp 3.0.2 with GregsEx; see "Moving to TextMateSharp
  3.0.2 (Phase 1)".
- **The published build's numbers** (Task 29): see "Startup and coloring in the published build
  (Phase 1)". Its run was on a busy machine, so the window's 300 ms and some keystroke budgets
  wait on a quiet run.

The user's manual check with JAWS, NVDA and Narrator on the published build is still to come
(Phase 1's Post-completion).
