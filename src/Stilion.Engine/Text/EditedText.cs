namespace Oire.Stilion.Engine.Text;

/// <summary>
/// A text after an edit, read without building it: the text before the edit, with the stretch
/// from <see cref="WindowStart"/> replaced by <see cref="Window"/>. Everything before the window
/// is the old text's, and everything after it the old text's, moved by <see cref="Delta"/>.
/// </summary>
/// <param name="old">The text before the edit.</param>
/// <param name="windowStart">Where the replaced stretch starts, in both texts.</param>
/// <param name="window">What the stretch holds after the edit.</param>
/// <param name="delta">How many characters the edit added; negative when it took some away.</param>
internal sealed class EditedText(TextRope old, int windowStart, string window, int delta) {
    /// <summary>The text before the edit.</summary>
    public TextRope Old { get; } = old;

    /// <summary>Where the replaced stretch starts.</summary>
    public int WindowStart { get; } = windowStart;

    /// <summary>What the replaced stretch holds after the edit.</summary>
    public string Window { get; } = window;

    /// <summary>Where the replaced stretch ends in the text after the edit.</summary>
    public int WindowEnd => WindowStart + Window.Length;

    /// <summary>How many characters the edit added; negative when it took some away.</summary>
    public int Delta { get; } = delta;

    /// <summary>How many characters the text has after the edit.</summary>
    public int Length => Old.Length + Delta;

    /// <summary>The character at <paramref name="index"/> after the edit.</summary>
    public char this[int index] =>
        index < WindowStart ? Old[index] : index < WindowEnd ? Window[index - WindowStart] : Old[index - Delta];

    /// <summary>The <paramref name="length"/> characters at <paramref name="start"/> after the edit.</summary>
    public string Substring(int start, int length) {
        if (length == 0) {
            return String.Empty;
        }

        return String.Create(length, (Text: this, Start: start), static (span, state) => {
            var (text, start) = state;
            var end = start + span.Length;
            var position = start;

            // Before the window, from the old text.
            var beforeEnd = Math.Min(end, text.WindowStart);
            if (position < beforeEnd) {
                text.Old.CopyTo(position, span[..(beforeEnd - position)]);
                span = span[(beforeEnd - position)..];
                position = beforeEnd;
            }

            // In the window.
            var windowEnd = Math.Min(end, text.WindowEnd);
            if (position < windowEnd) {
                text.Window.AsSpan(position - text.WindowStart, windowEnd - position).CopyTo(span);
                span = span[(windowEnd - position)..];
                position = windowEnd;
            }

            // After it, from the old text, moved.
            if (position < end) {
                text.Old.CopyTo(position - text.Delta, span);
            }
        });
    }
}
