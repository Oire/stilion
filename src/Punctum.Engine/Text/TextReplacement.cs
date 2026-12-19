namespace Oire.Punctum.Engine.Text;

/// <summary>An edit to make: the <paramref name="Length"/> characters at <paramref name="Start"/> replaced with <paramref name="Text"/>.</summary>
/// <param name="Start">Where the replaced characters start.</param>
/// <param name="Length">How many characters are replaced; 0 for an insertion.</param>
/// <param name="Text">What goes in their place; empty for a deletion.</param>
public sealed record TextReplacement(int Start, int Length, string Text) {
    /// <summary>Where the replaced characters end.</summary>
    public int End => Start + Length;
}
