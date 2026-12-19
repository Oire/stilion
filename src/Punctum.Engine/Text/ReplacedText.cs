namespace Oire.Punctum.Engine.Text;

/// <summary>
/// What Replace All makes of a text (<see cref="TextSearcher.ReplaceAll"/>): how many matches it
/// replaced, the one edit that makes it, from the first match's start to the last match's end, and
/// where a position of the old text, such as the selection's ends, goes in the new one.
/// </summary>
public sealed class ReplacedText {
    private readonly int[] oldStarts;
    private readonly int[] oldEnds;
    private readonly int[] newStarts;
    private readonly int[] newLengths;

    internal ReplacedText(
        TextReplacement? replacement,
        int[] oldStarts,
        int[] oldEnds,
        int[] newStarts,
        int[] newLengths,
        TextSearchError? error
    ) {
        Replacement = replacement;
        this.oldStarts = oldStarts;
        this.oldEnds = oldEnds;
        this.newStarts = newStarts;
        this.newLengths = newLengths;
        Error = error;
    }

    /// <summary>Nothing replaced, and why: the search failed.</summary>
    internal static ReplacedText Failed(TextSearchError error) => new(null, [], [], [], [], error);

    /// <summary>How many matches were replaced; 0 when the query isn't in the text, or the search failed.</summary>
    public int Count => oldStarts.Length;

    /// <summary>
    /// The one edit that replaces every match: the stretch from the first match's start to the last
    /// match's end, with the text between the matches kept. Null when nothing was replaced.
    /// </summary>
    public TextReplacement? Replacement { get; }

    /// <summary>Why the search failed; null when it ran.</summary>
    public TextSearchError? Error { get; }

    /// <summary>
    /// Where <paramref name="position"/> in the old text is in the new one: the same text, moved by
    /// what the replacements before it changed. A position inside a match goes to the start of its
    /// replacement, and one at a match's end to its replacement's end.
    /// </summary>
    public int MapPosition(int position) {
        // The last match starting at or before the position.
        var index = Array.BinarySearch(oldStarts, position);
        if (index < 0) {
            index = ~index - 1;
        }

        if (index < 0) {
            return position;
        }

        if (position >= oldEnds[index]) {
            return newStarts[index] + newLengths[index] + (position - oldEnds[index]);
        }

        return newStarts[index];
    }
}
