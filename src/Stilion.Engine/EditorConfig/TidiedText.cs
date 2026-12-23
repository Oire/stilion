using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>What <see cref="SaveTidier"/> does to a text.</summary>
/// <param name="Replacement">
/// Every edit as one replacement, from the first edit's start to the last one's end, so it can be
/// made, and undone, in one step.
/// </param>
/// <param name="Edits">Each edit on its own, in the old text's positions, in order.</param>
public sealed record TidiedText(TextReplacement Replacement, IReadOnlyList<TextReplacement> Edits) {
    /// <summary>The tidied text: <paramref name="text"/>, the text tidied, with <see cref="Replacement"/> made.</summary>
    public string ApplyTo(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return String.Concat(text.AsSpan(0, Replacement.Start), Replacement.Text, text.AsSpan(Replacement.End));
    }

    /// <summary>
    /// Where <paramref name="position"/> in the old text is in the tidied text: moved back by what
    /// was taken away before it, and to where taken-away whitespace was when it was inside it.
    /// </summary>
    public int MapPosition(int position) {
        var shift = 0;
        foreach (var edit in Edits) {
            if (position <= edit.Start) {
                break;
            }

            if (position < edit.End) {
                return edit.Start + shift;
            }

            shift += edit.Text.Length - edit.Length;
        }

        return position + shift;
    }
}
