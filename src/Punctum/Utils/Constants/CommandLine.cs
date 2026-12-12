namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// The command line options the app understands.
/// </summary>
internal static class CommandLine {
    /// <summary>
    /// Runs the smoke check (see <c>Smoke</c>) instead of opening the window, and exits with its
    /// result. The published build is checked with it.
    /// </summary>
    public const string Smoke = "--smoke";

    /// <summary>
    /// The file in the temporary folder a failed <see cref="Smoke"/> run writes its failure to.
    /// </summary>
    public const string SmokeFailureFileName = "punctum-smoke.txt";

    /// <summary>
    /// Measures coloring (see <c>ColoringMeasurer</c>) instead of opening the window, writes the
    /// measurements as JSON to the file after <see cref="Out"/>, and exits.
    /// </summary>
    public const string MeasureColoring = "--measure-coloring";

    /// <summary>Followed by the file <see cref="MeasureColoring"/> writes its measurements to.</summary>
    public const string Out = "--out";

    /// <summary>
    /// The file in the temporary folder a failed <see cref="MeasureColoring"/> run writes its
    /// failure to.
    /// </summary>
    public const string MeasureColoringFailureFileName = "punctum-measure-coloring.txt";
}
