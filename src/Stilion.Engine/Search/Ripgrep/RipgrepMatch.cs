namespace Oire.Stilion.Engine.Search.Ripgrep;

/// <summary>The data of a <c>match</c> message: a line with matches, or several when a match spans them.</summary>
/// <param name="Path">The file's path.</param>
/// <param name="Lines">The line or lines, with their line breaks, without the file's byte order mark.</param>
/// <param name="LineNumber">The first line's number, counted from 1 at each <c>\n</c>.</param>
/// <param name="Submatches">
/// The matches, in order; they never overlap. None when the only match is an empty one at the end of the file.
/// </param>
internal sealed record RipgrepMatch(
    RipgrepText Path,
    RipgrepText Lines,
    int LineNumber,
    IReadOnlyList<RipgrepSubmatch> Submatches
);
