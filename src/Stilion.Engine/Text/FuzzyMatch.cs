namespace Oire.Stilion.Engine.Text;

/// <summary>How well <see cref="FuzzyMatcher"/> found a pattern in a text, and where.</summary>
/// <param name="Score">The higher, the better the match. It means something only beside other scores of the same pattern.</param>
/// <param name="Ranges">
/// The characters matched, in UTF-16, in order: characters side by side are one range. Empty for an empty pattern.
/// </param>
public sealed record FuzzyMatch(int Score, IReadOnlyList<Range> Ranges);
