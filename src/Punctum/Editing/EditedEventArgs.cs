using Oire.Punctum.Engine.Text;

namespace Oire.Punctum.Editing;

/// <summary>One edit of an editor's text, as <c>EditorPage.Edited</c> raises it.</summary>
internal sealed class EditedEventArgs: EventArgs {
    private readonly Func<string>? readText;
    private string? text;
    private bool isRaised;

    /// <summary>An edit whose whole text after it is known already.</summary>
    /// <param name="change">
    /// What changed, with the characters it could have slid over (<see cref="TextChange.IncludingSlide"/>)
    /// and the whole selection it replaced, or for an undo or a redo the app ran, exactly what it took
    /// away and put back; null for an undo or a redo that left the text the same.
    /// </param>
    /// <param name="kind">Whether the edit was an undo or a redo the app ran, or anything else.</param>
    /// <param name="isUndoOrRedo">
    /// Whether the edit may have been an undo or a redo: one the app ran, or there was something to
    /// redo before or after it.
    /// </param>
    /// <param name="text">The whole text after the edit.</param>
    /// <param name="started">
    /// When the editor began to handle the edit, as a <see cref="System.Diagnostics.Stopwatch"/>
    /// timestamp: reading the text and finding the change come before the event, and coloring times
    /// the keystroke from here.
    /// </param>
    public EditedEventArgs(TextChange? change, EditKind kind, bool isUndoOrRedo, string text, long started) {
        Change = change;
        Kind = kind;
        IsUndoOrRedo = isUndoOrRedo || kind != EditKind.Edit;
        this.text = text ?? throw new ArgumentNullException(nameof(text));
        Started = started;
    }

    /// <summary>An edit whose whole text after it is read only if a handler asks for it.</summary>
    /// <param name="change">What changed, as the other constructor takes it.</param>
    /// <param name="kind">Whether the edit was an undo or a redo the app ran, or anything else.</param>
    /// <param name="isUndoOrRedo">Whether the edit may have been an undo or a redo.</param>
    /// <param name="readText">
    /// Reads the whole text after the edit, which costs the whole text: called the first time
    /// <see cref="Text"/> is read while the event is raised, if it is.
    /// </param>
    /// <param name="started">When the editor began to handle the edit.</param>
    public EditedEventArgs(TextChange? change, EditKind kind, bool isUndoOrRedo, Func<string> readText, long started) {
        Change = change;
        Kind = kind;
        IsUndoOrRedo = isUndoOrRedo || kind != EditKind.Edit;
        this.readText = readText ?? throw new ArgumentNullException(nameof(readText));
        Started = started;
    }

    /// <summary>
    /// What changed, with its slide and the selection it replaced; null for an undo or a redo that
    /// left the text the same, which may still have brought back other formats. For an undo or a
    /// redo the app ran (<see cref="Kind"/>), exactly what it took away and put back, as comparing
    /// the texts finds it, with no slide and no selection: the formats it brings back reach wider
    /// anyway, and coloring takes every line in view for changed (<see cref="IsUndoOrRedo"/>).
    /// </summary>
    public TextChange? Change { get; }

    /// <summary>
    /// Whether the edit is an undo or a redo the app ran, which the editor knows for sure, or
    /// anything else (<see cref="EditKind.Edit"/>).
    /// </summary>
    public EditKind Kind { get; }

    /// <summary>
    /// Whether the edit may have been an undo or a redo: one the app ran (<see cref="Kind"/>), or,
    /// for an undo reached some other way, a guess: one leaves something to redo, and the other
    /// starts with something to redo. So does the first edit after an undo.
    /// </summary>
    public bool IsUndoOrRedo { get; }

    /// <summary>
    /// The whole text after the edit, line breaks as <c>\n</c>. Unless the editor read it to find
    /// the change, it's built the first time it's read, which costs the whole text, so a handler
    /// that doesn't need it costs nothing for it; read it while the event is raised.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// It wasn't known, and is read for the first time after the event was raised, when the text
    /// may have changed again.
    /// </exception>
    public string Text {
        get {
            if (text is null) {
                if (isRaised || readText is null) {
                    throw new InvalidOperationException("The text after an edit is read while the edit is raised.");
                }

                text = readText();
            }

            return text;
        }
    }

    /// <summary>When the editor began to handle the edit, as a <see cref="System.Diagnostics.Stopwatch"/> timestamp.</summary>
    public long Started { get; }

    /// <summary>
    /// Says the event has been raised: <see cref="Text"/>, unless it's known or was read while the
    /// event was, can't be read any more.
    /// </summary>
    public void EndRaising() => isRaised = true;
}
