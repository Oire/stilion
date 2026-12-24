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
}
