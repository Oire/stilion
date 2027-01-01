using System.Text;
using Oire.Stilion.Coloring;
using Oire.Stilion.Coloring.Tom;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils.Constants;
using WxKit;
using NativeMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Editing;

/// <summary>
/// Puts a whole text into an editor a piece at a time, in the editor's font and color from the start: <see cref="PutNext"/>
/// until <see cref="IsDone"/>, then <see cref="Finish"/>. The GUI thread may do other work in between, but nothing may use
/// the editor before the end. Dispose of it, whether it ended or something failed, or the control stays frozen; what is in
/// by then stays there, for the caller to take away.
/// </summary>
/// <remarks>
/// <para>
/// RichEdit keeps every stretch of another script, such as a Cyrillic word between two spaces, as a run of its own. Given
/// a font once the text is in, it goes through them in a time that grows with their square: a megabyte of Russian took
/// over a minute, and a megabyte of English with one ß a line twenty seconds. So every piece goes in just before a
/// placeholder that has the font and the color already, which it takes over, at 80 to 100 ms a megabyte. Right to left
/// text, and characters outside the BMP, cost more, with the square of the piece's length: hence the short pieces.
/// </para>
/// <para>
/// Until the end the control is frozen (<see cref="TomDocument.Freeze"/>). Otherwise RichEdit lays out what is in by now
/// each time the event loop runs, for 100 ms, and starts over with the next piece, which made a large file take
/// a third longer. It does that once the file shows instead, a little at a time.
/// </para>
/// <para>
/// Each piece is read back, since RichEdit changes some characters as it takes them, so the whole text never is, which
/// would need several times its memory. The control raises no <see cref="TextCtrl.TextChanged"/>.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class TextFiller: IDisposable {
    /// <summary>How many characters go in at once.</summary>
    internal const int PieceLength = 32 * 1024;

    /// <summary>What stands at the end while the text goes in.</summary>
    private const string Placeholder = "x";

    private readonly TextCtrl editor;
    private readonly string text;
    private int taken;
    private bool isFrozen;

    /// <summary>What the editor holds, once it's found to differ from the text; null until then.</summary>
    private StringBuilder? held;

    /// <summary>Empties <paramref name="editor"/>, to put <paramref name="text"/> into it.</summary>
    /// <param name="editor">A multi-line Rich2 control that may be written to.</param>
    /// <param name="text">The text, its line breaks <c>\n</c> alone.</param>
    /// <param name="font">The font it's shown in.</param>
    /// <param name="color">Its color, a <c>COLORREF</c>.</param>
    public TextFiller(TextCtrl editor, string text, EditorFont font, int color) {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);

        this.editor = editor;
        this.text = text;
        using (var tom = TomDocument.Attach(editor)) {
            tom.Freeze();
            isFrozen = true;
        }

        var isReady = false;
        try {
            editor.ChangeValue(Placeholder);
            TextColorizer colorizer = new(editor);
            colorizer.SetFont(0, Placeholder.Length, font.FaceName, font.Size);
            colorizer.SetDefaultColor(color);
            isReady = true;
        } finally {
            if (!isReady) {
                Unfreeze();
            }
        }
    }

    /// <summary>Whether all of the text is in.</summary>
    public bool IsDone => taken == text.Length;

    /// <summary>What share of the text is in, from 0 to 1.</summary>
    public double Share => text.Length == 0 ? 1 : (double)taken / text.Length;

    /// <summary>Puts the next piece in.</summary>
    public void PutNext() {
        var end = Math.Min(taken + PieceLength, text.Length);
        if (end < text.Length && Char.IsHighSurrogate(text[end - 1])) {
            // Both halves of a character go in together.
            end--;
        }

        var piece = text[taken..end];
        var position = editor.LastPosition - Placeholder.Length;
        Replace(position, position, piece);
        var shown = editor.GetRange(position..(editor.LastPosition - Placeholder.Length));
        if (held is null && !String.Equals(shown, piece, StringComparison.Ordinal)) {
            held = new StringBuilder(text, 0, taken, text.Length);
        }

        held?.Append(shown);
        taken = end;
    }

    /// <summary>Ends it: the editor holds the text alone, unmodified, with nothing to undo.</summary>
    /// <returns>The text as the editor holds it: the same string when it changed nothing.</returns>
    public string Finish() {
        var end = editor.LastPosition;
        Replace(end - Placeholder.Length, end, String.Empty);
        Unfreeze();
        editor.EmptyUndoBuffer();
        editor.IsModified = false;
        return held?.ToString() ?? text;
    }

    /// <summary>Has the control lay out and draw again, if <see cref="Finish"/> hasn't, unless it's gone with its window.</summary>
    public void Dispose() {
        if (!editor.IsDisposed) {
            Unfreeze();
        }
    }

    /// <summary>Takes back the one <see cref="TomDocument.Freeze"/>.</summary>
    private void Unfreeze() {
        if (!isFrozen) {
            return;
        }

        using var tom = TomDocument.Attach(editor);
        tom.Unfreeze();
        isFrozen = false;
    }

    /// <summary>Replaces a stretch of the text, raising nothing: the text is no one's until it's whole.</summary>
    private void Replace(int start, int end, string replacement) {
        var mask = NativeMethods.SendMessage(editor.NativeHandle, RichEdit.EmSetEventMask, 0, 0);
        try {
            using var tom = TomDocument.Attach(editor);
            tom.Replace(start, end, replacement);
        } finally {
            NativeMethods.SendMessage(editor.NativeHandle, RichEdit.EmSetEventMask, 0, mask);
        }
    }
}
