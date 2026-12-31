# The editor's text

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

How its text is colored is in `docs/architecture/coloring.md`.

- **Every line or column the user sees comes from `LineMap`** (`EditorPage.Lines`), the text's
  lines split at `\n` alone, as the tokenizer, the change tracking, the status bar, Go to Line, the
  session and later language servers count them. RichEdit's line messages count display lines (a
  wrapped line is two or more, and so is a VT inside one), so they are never shown and never mixed
  with `LineMap`'s: `Viewport` takes the first and last display lines in view to character
  positions, and those to text lines. WxKit's `PositionFromColumnAndLine` and `GetLineLength` count
  display lines too, and right after an edit `EM_LINEINDEX` returns -1 once for a line RichEdit
  hasn't laid out yet (wxWidgets/wxWidgets#27500): `Viewport` falls back to `EM_CHARFROMPOS` then,
  and tests find line starts from the text.
- **Every paste and drop is plain text.** RichEdit takes the richest format it's offered, rich text
  with its colors, background, font and bold, which coloring doesn't set back; the editor's
  `AcceptsOnlyPlainText` has it take the plain text alone, in the format around it, and refuse data
  with no text, such as files and pictures. It leaves the text as it is, so every paste (Ctrl+V,
  Shift+Insert, the context menu) goes through `EditorPage.OnPaste` first (`Pasting`), which writes
  the clipboard's text (`SystemClipboard.TryGetText`) with `WriteText`, its line breaks and VT as `\n`. A dropped VT stays a VT.
- **One handler decides whether the control gets a key.** WxKit calls every handler of a control's event in the order
  they were added, and one `Skip()` among them gives the event to the control, even when another handler took it.
  `EditorPage` decides for the editor's keys: a second handler leaves that as it is (`TabSwitcher.Watch`), or Enter
  and Tab are typed twice, once by the page and once by RichEdit.
- **The clipboard belongs to one program at a time.** Windows' text controls do nothing, and say nothing, when another
  program has it open. So Stilion uses it through `SystemClipboard` alone, which tries for about 200 ms, and
  `ClipboardHandler` runs the control's own Cut and Copy and watches whether they worked. A failure is said once
  (`FailureMessages.ClipboardInUse`), in a message box, and a cut keeps the text. Every text field of a dialog
  calls `ClipboardHandler.AttachToField`; the explorer's rename field announces it, since a message box would end
  the rename. Open the clipboard for a window, never for none: when the other program did that too, Windows lets
  both in, and closing it takes it from that program. The numeric keypad's Insert and Delete raise no
  clipboard event in wxWidgets, so `EditorPage` runs them.
- **A whole text goes in through `TextFiller`**, 32,768 characters at a time, whether at once (`EditorPage.SetText`) or
  with the event loop running in between (`EditorPage.FillAsync`), in about the same time. Each piece takes its font and
  color from a placeholder it goes in before, and is read back, since RichEdit changes some characters; the whole text never
  is. The control is frozen through TOM meanwhile, or RichEdit lays out what is in after every piece, which takes a third
  longer; it lays the text out once it shows, 100 ms at a time.
  - **It may fail in the middle**, as when the memory runs out, so dispose of the filler, or the control stays frozen. Part of
    a text is no one's: `SetText` then leaves the page empty and its document `IsIncomplete`, which nothing saves or backs up,
    and `DocumentService.ShowOrClose` closes the tab in the same turn. The file, or the backup, still has the text.
  - **`FillAsync` is for a page that is on no tab yet** (`EditorTabs.CreatePage`): its text, lines and undo history are
    no one's until it ends. Then the page goes on a tab (`EditorTabs.Insert`, or `Replace` in the place of another), or is
    destroyed. Texts of 4 million characters and more are opened so (`DocumentService.PiecewiseLength`).
  - Letting the event loop run takes a real wait (`Task.Delay`), not a post: Windows gives posted messages before keys, so a
    Cancel would never come.
- **An edit is found by reading only around the selection** (`TextCtrl.GetRange`, which costs the same
  in a text of any length), and only otherwise by comparing the whole text. That may need more memory than is free: the page
  `IsBehind` then, with the lines and the text of before, and the next edit, or `CatchUp`, finds all it missed as one
  change. `EditorPage.Text` catches up first, or throws, so it's never an older text; code that changes the text by
  `Lines` and `GetText` alone, as `AutoIndenter` does, calls `TryCatchUp` before.
- **Word wrap** is the control's `DontWrap` style, changed as it's turned on and off
  (`EditorPage.IsWordWrapped`), which puts the first text line back at the top.
- **No soft line breaks.** RichEdit ends a line at a VT (U+000B) too, which the text's lines, the
  tokenizer's and the tracker's, don't: `EditorPage` types `\n` for Shift+Enter, as for Enter, and
  pasted VT and `\r` become `\n`. A file's text has only `\r\n` and `\r` turned into `\n`
  (`EditorPage.ToControlLineBreaks`); a form feed, NEL and VT stay characters. RichEdit itself turns
  LINE SEPARATOR into VT, PARAGRAPH SEPARATOR into a line break and U+FFFD into a space, so a file
  the editor doesn't hold as read is `Lossy` (`DocumentService.KeepsShownText`): Save asks first.
- **The editor's window is subclassed** (`SetWindowSubclass`) by `UiaProviderBlocker`,
  `AccessibleNamer` and `SidewaysScroller` (which scrolls sideways by a third of the width, as the
  plain Edit control does, rather than a character at a time), until WxKit offers a hook
  (trypsynth/wxkit#52, pull request trypsynth/wxkit#73). A subclass procedure is a static `UnmanagedCallersOnly` method, for Native
  AOT, and removes itself on `WM_NCDESTROY`.
