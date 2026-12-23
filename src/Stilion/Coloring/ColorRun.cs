namespace Oire.Stilion.Coloring;

/// <summary>
/// A stretch of text in one color.
/// </summary>
/// <param name="Start">
/// Where the run starts: relative to its line's start inside <see cref="LineTokenizer"/>, and a
/// position in the document once <see cref="LineTokenizer.GetRuns"/> returns it.
/// </param>
/// <param name="Length">How many characters the run covers.</param>
/// <param name="Color">The run's color as a Win32 <c>COLORREF</c> (<c>0x00BBGGRR</c>).</param>
internal readonly record struct ColorRun(int Start, int Length, int Color);
