namespace Oire.Stilion.Engine.Text;

/// <summary>Where a <see cref="TextSearcher"/> found its query: the <paramref name="Length"/> characters at <paramref name="Start"/>.</summary>
/// <param name="Start">Where the match starts in the text.</param>
/// <param name="Length">How many characters it covers; 0 for a regular expression's empty match.</param>
public sealed record TextSearchMatch(int Start, int Length) {
    /// <summary>Where the match ends.</summary>
    public int End => Start + Length;
}
