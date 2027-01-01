namespace Oire.Stilion.Measuring;

/// <summary>
/// The timings of one search, in milliseconds from <c>IWorkspace.SearchAsync</c>'s start, one for each run, in the
/// order they ran.
/// </summary>
/// <param name="Kind">Which search.</param>
/// <param name="Text">What was searched for.</param>
/// <param name="ResultCount">How many matches it gave, the same in every run.</param>
/// <param name="IsLimitReached">Whether it stopped at the most matches a search gives.</param>
/// <param name="FirstResultMs">Until the first batch of matches came.</param>
/// <param name="EndMs">Until the search ended.</param>
internal sealed record SearchTimings(
    SearchKind Kind,
    string Text,
    int ResultCount,
    bool IsLimitReached,
    IReadOnlyList<double> FirstResultMs,
    IReadOnlyList<double> EndMs
);
