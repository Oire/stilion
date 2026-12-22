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
- **Every paste is plain text.** RichEdit pastes the richest format on the clipboard, rich text with
  its colors, background, font and bold, which coloring doesn't set back. Every paste (Ctrl+V,
  Shift+Insert, the context menu) reaches wxWidgets' `wxEVT_TEXT_PASTE` first; `EditorPage`
  handles it by writing the clipboard's text with `WriteText`, so pasted text takes the format
  around it, with its line breaks and VT as `\n`.
  Text dragged in and dropped comes in plain too: `RichEditOleCallback`, our own
  `IRichEditOleCallback` set with `EM_SETOLECALLBACK` in place of wxWidgets', takes only Unicode or
  ANSI text in `QueryAcceptData` and refuses rich text alone, files and pictures. It picks the
  format but can't change the text, so a dropped VT stays a VT.
- **No soft line breaks.** RichEdit ends a line at a VT (U+000B) too, which the text's lines, the
  tokenizer's and the tracker's, don't: `EditorPage` types `\n` for Shift+Enter, as for Enter, and
  pasted VT and `\r` become `\n`. A file's text has only `\r\n` and `\r` turned into `\n`
  (`EditorPage.ToControlLineBreaks`); a form feed, NEL and VT stay characters. RichEdit itself turns
  LINE SEPARATOR into VT, PARAGRAPH SEPARATOR into a line break and U+FFFD into a space, so a file
  the editor doesn't hold as read is `Lossy` (`DocumentService.KeepsShownText`): Save asks first.
- **The editor's window is subclassed** (`SetWindowSubclass`) by `UiaProviderBlocker`,
  `AccessibleNamer` and `SidewaysScroller` (which scrolls sideways by a third of the width, as the
  plain Edit control does, rather than a character at a time), until WxKit offers a hook
  (trypsynth/wxkit#52). A subclass procedure is a static `UnmanagedCallersOnly` method, for Native
  AOT, and removes itself on `WM_NCDESTROY`.
