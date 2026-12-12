using CommandLine = Oire.Punctum.Utils.Constants.CommandLine;
using ExitCode = Oire.Punctum.Utils.Constants.ExitCode;

namespace Oire.Punctum;

/// <summary>What the command line asks the app to do.</summary>
/// <param name="IsSmoke"><see cref="CommandLine.Smoke"/>: run the smoke check and exit.</param>
/// <param name="IsMeasuringColoring"><see cref="CommandLine.MeasureColoring"/>: measure coloring and exit.</param>
/// <param name="OutputPath">
/// The file after <see cref="CommandLine.Out"/>; null when there's no <see cref="CommandLine.Out"/>,
/// or nothing after it.
/// </param>
internal sealed record StartupOptions(bool IsSmoke, bool IsMeasuringColoring, string? OutputPath) {
    /// <summary>Whether the app runs a check and exits with its result, rather than opening the window.</summary>
    public bool IsCheckRun => IsSmoke || IsMeasuringColoring;

    /// <summary>Reads <paramref name="args"/>, the command line; options it doesn't know are ignored.</summary>
    public static StartupOptions Parse(string[] args) {
        ArgumentNullException.ThrowIfNull(args);

        var outIndex = Array.IndexOf(args, CommandLine.Out);
        return new StartupOptions(
            args.Contains(CommandLine.Smoke, StringComparer.Ordinal),
            args.Contains(CommandLine.MeasureColoring, StringComparer.Ordinal),
            outIndex >= 0 && outIndex + 1 < args.Length ? args[outIndex + 1] : null
        );
    }

    /// <summary>
    /// The exit code: the check's result when the event loop ended cleanly after a check run, and
    /// otherwise the event loop's own.
    /// </summary>
    /// <param name="loopResult">What <c>Application.Run</c> returned.</param>
    /// <param name="runResult">The check's result, <see cref="ExitCode.Error"/> when it didn't finish.</param>
    public int GetExitCode(int loopResult, int runResult) =>
        IsCheckRun && loopResult == ExitCode.Success ? runResult : loopResult;
}
