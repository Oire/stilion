# Coloring

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

`docs/spikes/coloring.md` holds the coloring spike's results and verdicts: Native AOT kept,
TextMate rather than tree-sitter, RichEdit with its own UI Automation provider refused (the
user's decision after the JAWS and NVDA manual check), the fallbacks in order, and what Scintilla
needs for JAWS. Read it before changing how the editor is colored.

- **Colors through `SetStyles` only.** Colors go on through WxKit's `TextCtrl.SetStyles`
  (`TextColorizer`), the theme's default color included (`TextColorizer.SetDefaultColor`), and so
  does the editor's font (`TextColorizer.SetFont`, `EditorPage.TextFont`); the background goes
  through `BackgroundColor`, which leaves the modified flag alone. Never
  through `TextCtrl.SetStyle`, which is undoable, nor the control's own `Font`, which goes into the
  undo history, nor `SetDefaultStyle`, which goes through the selection (trypsynth/wxkit#42): moving
  the selection makes screen readers announce it. On Windows, WxKit's native shim colors through
  RichEdit's Text Object Model, one range moved from run to run (trypsynth/wxkit#38).
- **Coloring leaves editing alone.** `SetStyles` freezes the document, suspends undo
  (`tomSuspend`, then `tomResume`), keeps the modified flag, turns `ENM_CHANGE` off and draws the
  control once, when every color is set. The text, the selection (a backward one with its caret at
  its start too), the insertion point and the scroll position stay as they were, and an undo right
  after coloring undoes only the user's last edit. A run outside the text colors nothing. A view
  scrolled part way into a line stays there, and a read-only editor is colored and stays read-only.
  `ColoringLeavesEditingAloneTests` prove each of these in the editor as Stilion builds it; keep it
  that way.
- **`TextChanged` during coloring.** RichEdit sends `EN_CHANGE` for every color it sets, even with
  undo suspended; with `ENM_CHANGE` off while `SetStyles` colors, the control raises no
  `TextChanged` for colors.
- **The final paragraph mark.** `SetStyles` styles the text up to `LastPosition`, not RichEdit's
  final paragraph mark after it, and text written after a final line break, or into an empty
  editor, takes that mark's format: the control's own color and font. The controller colors all
  written text anyway; with no controller, `EditorPage` colors text an edit adds at the end, and
  it puts the font on such text either way (trypsynth/wxkit#42). The tab stop
  (`TextCtrl.SetDefaultTabInterval`) is measured in the editor's font, so it's set again when the font
  changes, and after other text is put in, which brings RichEdit's own back.
- **Never set the font of a long stretch at once.** RichEdit keeps each word of another script as a run of its own, and
  goes through a stretch's runs in a time that grows with their square: a megabyte of Russian took over a minute. New text
  goes in with its font already (`TextFiller`, in `editor.md`), and `TextColorizer.SetFont` sets another 512 characters at a
  time. Setting a color costs nothing of the kind.
- **COM objects released at once.** WxKit releases the TOM objects its shim takes; coloring holds
  none of its own. A COM object Stilion does take (TOM's `ITextDocument` and `ITextRange`, for
  replacing a range without moving the selection, `TomDocument.Replace`, until WxKit offers it:
  "Waiting upstream") gets a wrapper of its own (`UniqueComInterfaceMarshaller`, or `CreateObjectFlags.UniqueInstance`)
  and is released with `ComObject.FinalRelease` as soon as it's used, not left to the finalizer.
- **RichEdit stays loaded.** `RichEditLibrary.KeepLoaded`, called before the first text control, keeps
  `msftedit.dll` until the process ends. wxWidgets unloads it as it ends, and COM, leaving the GUI thread
  later, crashes on whatever text a screen reader or UI Automation still holds (wxWidgets/wxWidgets#27618). The
  published `stilion.exe` never got that far, since .NET doesn't leave COM under Native AOT; the Debug build and
  the tests did.
- **COM vtables.** `[GeneratedComInterface]` builds the vtable in declaration order, so a missing
  or misplaced method calls the wrong slot and crashes or, worse, silently does something else.
  Every COM interface Stilion declares (`ITextDocument` in `Coloring/Tom`, and any other, such as
  `IAccPropServices` for the editor's and the rename field's name) declares every method of its header in its exact
  place, `IDispatch`'s four first when it derives from it: the ones Stilion calls typed, the rest
  placeholders named `Unused<header name>`, each with its slot number (counting `IUnknown`'s three)
  in its doc comment. `tom.h`'s `long` is `int`. Check a new method's slot against the header
  before calling it.
- **Never set a color the text already shows.** Each color set is work for RichEdit;
  `ShownColorTracker` keeps what each of the tokenizer's lines shows (the line starts are the
  tokenizer's alone), and the controller colors only the stretches that differ. RichEdit gives a
  typed character the format of the one before it, which may not be where comparing the texts put
  the edit (typing `=` after `x ` in `x = 1`), so `EditorPage`, which owns the one
  `TextChangeTracker` and raises `Edited`, gives each change with its slide
  (`TextChange.IncludingSlide`), and the controller colors every character it could have slid over.
  Text pasted or typed over a selection takes one format, all of it, so the page remembers the
  selection (at idle time, before each key, after each edit) and an edit that touches it counts all
  of it as replaced, recolored even where the texts agree. An undo or a redo brings text back in its old formats, wider than the
  change and even with the text unchanged, so an edit with anything to redo before or after it
  (`EM_CANREDO`) forgets what every line shows (`ShownColorTracker.Forget`) and recolors the view.
  With no controller (coloring off, or no grammar), the page sets the default color again,
  through `SetStyles`, after such an edit.
- **An edit tokenizes at once only through the view.** `LineTokenizer.Apply` stops at the last line
  in view (or where the state settles); the lines after it whose state changed, the margin
  included, keep the colors they show until the idle time tokenizes them again in 8 ms steps. A
  scroll, a jump or a resize tokenizes what it brings into view at once. Each line keeps the state
  it was tokenized from, so tokenizing again stops where the state settles after any number of
  edits; the tokenizer hands the controller every line it tokenized (`TakeTokenizedLines`), which
  marks them out of date in `ShownColorTracker`.
- **RichEdit's own UI Automation provider is refused.** `UiaProviderBlocker` subclasses the
  editor's window and answers `WM_GETOBJECT` for `UiaRootObjectId` with 0, so UI Automation
  clients read the editor through UI Automation's own RichEdit proxy. `EditorPage` attaches it
  right after creating the editor, before anything can ask for the provider: one already handed out
  stays in use by the client that has it. Why: with RichEdit's own provider, every color set raises
  one or two UI Automation text changes and as many value changes, passed on as WinEvents too, and
  once any UI Automation client, such as JAWS, has touched the control, every color costs 0.6 to
  5 ms instead of about 5 µs, 100 to 1,000 times slower. Nothing in TOM or the event mask stops
  either. With the provider refused, coloring is silent on both channels and fast, and MSAA,
  which JAWS and NVDA read RichEdit through with TOM, is unchanged. The cost is UI Automation
  clients' (Narrator's, and others' such as Voice Access): the proxy raises no text change or
  value change for typing, and its Value pattern stops at 4,095 characters. The manual check
  found JAWS and NVDA echo typing and Backspace, but no screen reader says what an undo put back
  (Phase 1 announces it), and Narrator doesn't read Backspace. Every RichEdit editor gets the
  blocker; taking it off needs the silence tests and the measurements run again, with JAWS
  running.
