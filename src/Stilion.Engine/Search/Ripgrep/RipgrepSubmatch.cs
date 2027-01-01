namespace Oire.Stilion.Engine.Search.Ripgrep;

/// <summary>Where a match is in its message's <see cref="RipgrepMatch.Lines"/>, in bytes.</summary>
/// <param name="Start">Where it starts.</param>
/// <param name="End">Where it ends: the byte after its last.</param>
internal readonly record struct RipgrepSubmatch(int Start, int End);
