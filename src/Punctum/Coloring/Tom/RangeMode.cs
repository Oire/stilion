namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// How <see cref="TomColorizer.Apply"/> reaches each run's text. Both stay until the measurements
/// (Task 11 of the coloring spike) show which is faster.
/// </summary>
internal enum RangeMode {
    /// <summary>A new range from <c>ITextDocument::Range</c> for every run.</summary>
    RangePerRun,

    /// <summary>One range, moved to each run with <c>ITextRange::SetRange</c>.</summary>
    MovedRange,
}
