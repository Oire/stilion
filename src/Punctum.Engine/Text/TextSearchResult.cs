namespace Oire.Punctum.Engine.Text;

/// <summary>
/// What a find found: a match, whether the search wrapped past the end (or the start) of the text to
/// find it, or why it couldn't search. No match and no error means the query isn't in the text.
/// </summary>
/// <param name="Match">The match found; null when none was, or the search failed.</param>
/// <param name="IsWrapped">Whether the match was found only by going on from the other end of the text.</param>
/// <param name="Error">Why the search failed; null when it ran.</param>
public sealed record TextSearchResult(TextSearchMatch? Match, bool IsWrapped, TextSearchError? Error) {
    /// <summary>The query isn't in the text.</summary>
    public static TextSearchResult NotFound { get; } = new(null, false, null);

    /// <summary>Whether a match was found.</summary>
    public bool IsFound => Match is not null;
}
