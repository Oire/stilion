namespace Oire.Stilion.Coloring;

/// <summary>
/// A range of lines, both ends included, counted from 0.
/// </summary>
/// <param name="First">The first line of the range.</param>
/// <param name="Last">The last line of the range; never before <paramref name="First"/>.</param>
internal readonly record struct LineRange(int First, int Last) {
    /// <summary>How many lines the range holds.</summary>
    public int Count => Last - First + 1;

    /// <summary>Whether <paramref name="line"/> is inside the range.</summary>
    public bool Contains(int line) => First <= line && line <= Last;
}
