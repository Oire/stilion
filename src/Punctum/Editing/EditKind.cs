namespace Oire.Punctum.Editing;

/// <summary>What made an edit of an editor's text, as far as the editor knows.</summary>
internal enum EditKind {
    /// <summary>
    /// Typing, a paste, a cut, a drop, or text written by code: anything but an undo or a redo the
    /// app ran. An undo reached some other way, if one remains, comes as this too.
    /// </summary>
    Edit,

    /// <summary>An undo the app ran (<c>EditorPage.Undo</c>): Edit, Undo, from the menu, the context menu or Ctrl+Z.</summary>
    Undo,

    /// <summary>A redo the app ran (<c>EditorPage.Redo</c>): Edit, Redo, from the menu, the context menu, Ctrl+Y or Ctrl+Shift+Z.</summary>
    Redo,
}
