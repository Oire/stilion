namespace Oire.Stilion.Measuring;

/// <summary>
/// What <c>--measure-search</c> writes: the machine and build measured on, and the timings of each search and of
/// listing the files. Of each series, the first run is the first of its kind since the project was made.
/// </summary>
/// <param name="MeasuredAt">When the run started.</param>
/// <param name="Processor">The processor's name, as Windows gives it.</param>
/// <param name="Windows">The Windows version, with its build number.</param>
/// <param name="Runtime">The .NET runtime.</param>
/// <param name="IsNativeAot">
/// Whether the executable was published with Native AOT, rather than run under the JIT.
/// </param>
/// <param name="IsDebugBuild">Whether it's a Debug build, whose numbers say nothing about the budgets.</param>
/// <param name="Ripgrep">The full path of the ripgrep that searched.</param>
/// <param name="FileCount">How many source files of the project a search looks into.</param>
/// <param name="Searches">The timings of each <see cref="SearchKind"/>.</param>
/// <param name="ListingMs">
/// Listing the project's files, as Quick Open does, from <c>IWorkspace.ListFilesAsync</c>'s start to its end, in
/// milliseconds, one for each run.
/// </param>
internal sealed record SearchMeasurements(
    DateTimeOffset MeasuredAt,
    string Processor,
    string Windows,
    string Runtime,
    bool IsNativeAot,
    bool IsDebugBuild,
    string Ripgrep,
    int FileCount,
    IReadOnlyList<SearchTimings> Searches,
    IReadOnlyList<double> ListingMs
);
