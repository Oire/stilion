namespace Oire.Punctum.Measuring;

/// <summary>
/// What <c>--measure-coloring</c> writes: the machine and build measured on, and the measurements
/// of each sample.
/// </summary>
/// <param name="MeasuredAt">When the run started.</param>
/// <param name="Processor">The processor's name, as Windows gives it.</param>
/// <param name="Windows">The Windows version, with its build number.</param>
/// <param name="Runtime">The .NET runtime.</param>
/// <param name="IsNativeAot">
/// Whether the executable was published with Native AOT, rather than run under the JIT.
/// </param>
/// <param name="IsDebugBuild">Whether it's a Debug build, whose numbers say nothing about the budgets.</param>
/// <param name="LineCount">How many lines each sample has.</param>
/// <param name="Samples">The measurements of each language.</param>
internal sealed record ColoringMeasurements(
    DateTimeOffset MeasuredAt,
    string Processor,
    string Windows,
    string Runtime,
    bool IsNativeAot,
    bool IsDebugBuild,
    int LineCount,
    IReadOnlyList<SampleMeasurements> Samples
);
