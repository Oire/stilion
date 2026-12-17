using Oire.Punctum.Engine.Text;

namespace Oire.Punctum.Editing;

/// <summary>One edit of an editor's text, as <c>EditorPage.Edited</c> raises it.</summary>
/// <param name="change">
/// What changed, with the characters it could have slid over (<see cref="TextChange.IncludingSlide"/>)
/// and the whole selection it replaced; null for an undo or a redo that left the text the same.
/// </param>
/// <param name="isUndoOrRedo">
/// Whether the edit may have been an undo or a redo: there was something to redo before or after it.
/// </param>
/// <param name="text">The whole text after the edit.</param>
/// <param name="started">
/// When the editor began to handle the edit, as a <see cref="System.Diagnostics.Stopwatch"/>
/// timestamp: reading the text and finding the change come before the event, and coloring times
/// the keystroke from here.
/// </param>
internal sealed class EditedEventArgs(TextChange? change, bool isUndoOrRedo, string text, long started): EventArgs {
    /// <summary>
    /// What changed, with its slide and the selection it replaced; null for an undo or a redo that
    /// left the text the same, which may still have brought back other formats.
    /// </summary>
    public TextChange? Change { get; } = change;

    /// <summary>
    /// Whether the edit may have been an undo or a redo: one leaves something to redo, and the other
    /// starts with something to redo. So does the first edit after an undo.
    /// </summary>
    public bool IsUndoOrRedo { get; } = isUndoOrRedo;

    /// <summary>The whole text after the edit, line breaks as <c>\n</c>.</summary>
    public string Text { get; } = text ?? throw new ArgumentNullException(nameof(text));

    /// <summary>When the editor began to handle the edit, as a <see cref="System.Diagnostics.Stopwatch"/> timestamp.</summary>
    public long Started { get; } = started;
}
