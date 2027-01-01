namespace Oire.Stilion.Engine.Search;

/// <summary>One match of a <see cref="SearchQuery"/>, where the editor shows it.</summary>
/// <param name="Path">The file's path, as the search gave it.</param>
/// <param name="Line">The line the match starts on, counted from 1.</param>
/// <param name="Column">The column it starts at, counted from 1 in UTF-16 code units, as in the editor.</param>
/// <param name="Length">
/// How many UTF-16 code units it covers, a line break being one, as in the editor; 0 for a regular expression's empty
/// match.
/// </param>
/// <param name="Preview">
/// The line it starts on, without its line break. A long line is cut around the match, with <see cref="Ellipsis"/> where
/// text was left out, so <paramref name="Column"/> isn't always a place in it.
/// </param>
public sealed record SearchMatch(string Path, int Line, int Column, int Length, string Preview) {
    /// <summary>What stands at each end of a <see cref="Preview"/> where the line was cut.</summary>
    public const string Ellipsis = "…";

    /// <summary>
    /// Whether <see cref="Preview"/> is the line just as the file had it: false when it was cut, or when the file is in a
    /// legacy encoding, in which only ASCII characters are known.
    /// </summary>
    public bool IsPreviewExact { get; init; } = true;

    /// <summary>
    /// Whether <paramref name="line"/>, a line read from the file now, has what <see cref="Preview"/> shows of the match's.
    /// </summary>
    /// <param name="line">The line, without its line break.</param>
    /// <param name="codePage">The encoding the file was read with.</param>
    public bool IsOn(string line, int codePage) {
        ArgumentNullException.ThrowIfNull(line);

        var shown = Preview.AsSpan();
        shown = shown.StartsWith(Ellipsis) ? shown[Ellipsis.Length..] : shown;
        shown = shown.EndsWith(Ellipsis) ? shown[..^Ellipsis.Length] : shown;
        return line.AsSpan().Contains(shown, StringComparison.Ordinal)
            || (!IsPreviewExact && RipgrepJsonParser.ReadAsLegacy(line, codePage).AsSpan().Contains(shown, StringComparison.Ordinal));
    }
}
