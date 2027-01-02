namespace Oire.Stilion.Utils.Constants;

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
    public const string SmokeFailureFileName = $"{App.CommandName}-smoke.txt";

    /// <summary>
    /// Measures coloring (see <c>ColoringMeasurer</c>) instead of opening the window, writes the
    /// measurements as JSON to the file after <see cref="Out"/>, and exits.
    /// </summary>
    public const string MeasureColoring = "--measure-coloring";

    /// <summary>
    /// Measures search (see <c>SearchMeasurer</c>), with no window, writes the measurements as JSON to the file after
    /// <see cref="Out"/>, and exits.
    /// </summary>
    public const string MeasureSearch = "--measure-search";

    /// <summary>
    /// Followed by the file <see cref="MeasureColoring"/> or <see cref="MeasureSearch"/> writes its measurements to.
    /// </summary>
    public const string Out = "--out";

    /// <summary>
    /// The file in the temporary folder a failed <see cref="MeasureColoring"/> run writes its
    /// failure to.
    /// </summary>
    public const string MeasureColoringFailureFileName = $"{App.CommandName}-measure-coloring.txt";

    /// <summary>
    /// The file in the temporary folder a failed <see cref="MeasureSearch"/> run writes its failure to.
    /// </summary>
    public const string MeasureSearchFailureFileName = $"{App.CommandName}-measure-search.txt";

    /// <summary>
    /// Prints the version to the terminal, file or pipe the command was typed in, and exits. The
    /// <c>stilion</c> command waits for it only when it comes first.
    /// </summary>
    public const string Version = "--version";

    /// <summary>
    /// Followed by a name the copy claims in place of <see cref="App.InstanceName"/>: a Stilion of its
    /// own, apart from the one in use, which keeps its files in the temporary folder, as a check run
    /// does. Tests start copies with it, so they never reach a Stilion the user is running.
    /// </summary>
    public const string Instance = "--instance";

    /// <summary>
    /// Opens Settings on its File Associations page, in the running copy when there's one. The installer's last page
    /// starts Stilion with it.
    /// </summary>
    public const string FileAssociations = "--file-associations";

    /// <summary>
    /// What an argument that is an option starts with; any other argument is a folder or a file to open.
    /// </summary>
    public const string OptionPrefix = "--";

    /// <summary>
    /// The first string of the message a copy hands the running one (<c>CommandLineRouter</c>), before
    /// its current folder and the paths: a message without it, from another version, opens nothing.
    /// </summary>
    public const string HandOverFormat = $"{App.CommandName}-open-1";

    /// <summary>
    /// The first string in place of <see cref="HandOverFormat"/> when the command line has <see cref="FileAssociations"/>
    /// too. A copy from before that option can't read it, and brings its window forward.
    /// </summary>
    public const string HandOverFileAssociationsFormat = $"{App.CommandName}-file-associations-1";
}
