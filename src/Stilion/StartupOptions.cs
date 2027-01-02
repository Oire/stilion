using System.Globalization;
using System.Text.RegularExpressions;
using Oire.Stilion.Engine.Utils;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion;

/// <summary>What the command line asks the app to do.</summary>
/// <param name="IsSmoke"><see cref="CommandLine.Smoke"/>: run the smoke check and exit.</param>
/// <param name="IsMeasuringColoring"><see cref="CommandLine.MeasureColoring"/>: measure coloring and exit.</param>
/// <param name="IsMeasuringSearch"><see cref="CommandLine.MeasureSearch"/>: measure search and exit.</param>
/// <param name="OutputPath">
/// The file after <see cref="CommandLine.Out"/>; null when there's no <see cref="CommandLine.Out"/>,
/// or nothing after it.
/// </param>
internal sealed partial record StartupOptions(
    bool IsSmoke,
    bool IsMeasuringColoring,
    bool IsMeasuringSearch,
    string? OutputPath
) {
    /// <summary>
    /// The folders and files to open, as typed: every argument that isn't an option, nor the value of
    /// one, in order. <see cref="Resolve"/> finds what each is.
    /// </summary>
    public IReadOnlyList<string> Paths { get; init; } = [];

    /// <summary>
    /// The name after <see cref="CommandLine.Instance"/>, which the copy claims in place of the app's
    /// own; null when there's none.
    /// </summary>
    public string? InstanceName { get; init; }

    /// <summary><see cref="CommandLine.Version"/>: print the version and exit.</summary>
    public bool IsVersion { get; init; }

    /// <summary><see cref="CommandLine.FileAssociations"/>: open Settings on its File Associations page.</summary>
    public bool IsForFileAssociations { get; init; }

    /// <summary>Whether the app runs a check and exits with its result, rather than opening the window.</summary>
    public bool IsCheckRun => IsSmoke || IsMeasuringColoring || IsMeasuringSearch;

    /// <summary>
    /// Whether the copy runs apart from the Stilion in use (<see cref="CommandLine.Instance"/>), its
    /// files in the temporary folder.
    /// </summary>
    public bool IsSeparateInstance => InstanceName is not null;

    /// <summary>
    /// Reads <paramref name="args"/>, the command line: the options it knows, and every other argument
    /// as a path to open; an option it doesn't know is ignored.
    /// </summary>
    public static StartupOptions Parse(string[] args) {
        ArgumentNullException.ThrowIfNull(args);

        List<string> paths = [];
        string? outputPath = null;
        string? instanceName = null;
        var isVersion = false;
        var isForFileAssociations = false;
        for (var index = 0; index < args.Length; index++) {
            var argument = args[index];
            if (!argument.StartsWith(CommandLine.OptionPrefix, StringComparison.Ordinal)) {
                paths.Add(WithoutStrayQuote(argument));
                continue;
            }

            // An option followed by its value takes it, unless the command line ends first.
            if (argument == CommandLine.Out || argument == CommandLine.Instance) {
                var value = index + 1 < args.Length ? args[++index] : null;
                if (argument == CommandLine.Out) {
                    outputPath = value;
                } else {
                    instanceName = String.IsNullOrEmpty(value) ? null : value;
                }
            } else if (argument == CommandLine.Version) {
                isVersion = true;
            } else if (argument == CommandLine.FileAssociations) {
                isForFileAssociations = true;
            }
        }

        return new StartupOptions(
            args.Contains(CommandLine.Smoke, StringComparer.Ordinal),
            args.Contains(CommandLine.MeasureColoring, StringComparer.Ordinal),
            args.Contains(CommandLine.MeasureSearch, StringComparer.Ordinal),
            outputPath
        ) {
            Paths = paths,
            InstanceName = instanceName,
            IsVersion = isVersion,
            IsForFileAssociations = isForFileAssociations,
        };
    }

    /// <summary>
    /// The exit code: the check's result when the event loop ended cleanly after a check run, and
    /// otherwise the event loop's own.
    /// </summary>
    /// <param name="loopResult">What <c>Application.Run</c> returned.</param>
    /// <param name="runResult">The check's result, <see cref="ExitCode.Error"/> when it didn't finish.</param>
    public int GetExitCode(int loopResult, int runResult) =>
        IsCheckRun && loopResult == ExitCode.Success ? runResult : loopResult;

    /// <summary>
    /// What each of <paramref name="paths"/> asks to open (<see cref="ResolvePath"/>), in order.
    /// Reads the file system, so call it off the GUI thread: a path on a network share may take a while.
    /// </summary>
    /// <param name="paths">The paths as typed, such as <see cref="Paths"/>.</param>
    /// <param name="currentFolder">The folder the command was typed in, which relative paths resolve against.</param>
    public static IReadOnlyList<OpenRequest> Resolve(IEnumerable<string> paths, string currentFolder) {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrEmpty(currentFolder);

        return [.. paths.Select(path => ResolvePath(path, currentFolder))];
    }

    /// <summary>
    /// What <paramref name="argument"/> asks to open: <c>&lt;folder&gt;</c> or
    /// <c>&lt;file&gt;[:line[:column]]</c>, relative to <paramref name="currentFolder"/> unless it's a
    /// full path, a drive letter's or a share's.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A path that's there as typed is that folder or file, even when it ends in a colon and a number.
    /// Otherwise a colon and a number at the end are the line, and a second colon and number the column,
    /// both counted from 1; a 0 is 1, and a number too large for an <see cref="Int32"/> the largest one.
    /// The colon after a drive letter is never taken for a line: <c>C:\a.cs:12:5</c> is line 12,
    /// column 5 of <c>C:\a.cs</c>. A single letter before a colon and a number, such as <c>a:12</c>, is
    /// a file named so, at that line, never a path relative to that drive.
    /// </para>
    /// <para>
    /// A file that isn't there is a new file when its folder is (<see cref="OpenRequestKind.NewFile"/>),
    /// as the master plan's command line has it; a path whose folder isn't there, or that ends in a
    /// separator and isn't a folder, can't be opened (<see cref="OpenRequestKind.Missing"/>). One that can't be looked at,
    /// as in a folder that denies access, is a file, never a new one. A folder given with a line opens the folder.
    /// </para>
    /// </remarks>
    public static OpenRequest ResolvePath(string argument, string currentFolder) {
        ArgumentNullException.ThrowIfNull(argument);
        ArgumentException.ThrowIfNullOrEmpty(currentFolder);

        if (FullPathOf(argument, currentFolder) is { } asTyped) {
            if (Directory.Exists(asTyped)) {
                return new OpenRequest(OpenRequestKind.Folder, Path.TrimEndingDirectorySeparator(asTyped));
            }

            if (File.Exists(asTyped)) {
                return new OpenRequest(OpenRequestKind.File, asTyped);
            }
        }

        var target = argument;
        int? line = null;
        int? column = null;
        var match = PositionSuffix().Match(argument);
        if (match.Success) {
            target = match.Groups["path"].Value;
            line = NumberOf(match.Groups["line"].Value);
            column = match.Groups["column"].Success ? NumberOf(match.Groups["column"].Value) : null;
        }

        if (FullPathOf(target, currentFolder) is not { } path) {
            return new OpenRequest(OpenRequestKind.Missing, argument);
        }

        if (line is not null) {
            if (File.Exists(path)) {
                return new OpenRequest(OpenRequestKind.File, path, line, column);
            }

            if (Directory.Exists(path)) {
                return new OpenRequest(OpenRequestKind.Folder, Path.TrimEndingDirectorySeparator(path));
            }
        }

        // Meant for a folder, which isn't there.
        if (Path.EndsInDirectorySeparator(path)) {
            return new OpenRequest(OpenRequestKind.Missing, Path.TrimEndingDirectorySeparator(path));
        }

        // It can't be looked at, so it's no new file: opening it says why.
        if (PathPresence.MayBeThere(path)) {
            return new OpenRequest(OpenRequestKind.File, path, line, column);
        }

        return Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder)
            ? new OpenRequest(OpenRequestKind.NewFile, path, line, column)
            : new OpenRequest(OpenRequestKind.Missing, path);
    }

    /// <summary>
    /// The path meant by <paramref name="argument"/>: a folder typed as <c>"C:\my folder\"</c> comes as
    /// <c>C:\my folder"</c>, because Windows programs read a backslash before a quote as that quote. No
    /// path holds a quote, so one at the end was the folder's backslash.
    /// </summary>
    private static string WithoutStrayQuote(string argument) =>
        argument.EndsWith('"') ? argument[..^1] + Path.DirectorySeparatorChar : argument;

    /// <summary>The full path of <paramref name="path"/> from <paramref name="currentFolder"/>; null when it's no path.</summary>
    private static string? FullPathOf(string path, string currentFolder) {
        if (path.Length == 0) {
            return null;
        }

        try {
            return Path.GetFullPath(path, currentFolder);
        } catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) {
            return null;
        }
    }

    /// <summary>A line or a column as typed, digits alone: at least 1, at most <see cref="Int32.MaxValue"/>.</summary>
    internal static int NumberOf(string digits) =>
        Int32.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? Math.Max(1, number)
            : Int32.MaxValue;

    /// <summary>
    /// A path, then <c>:line</c>, then perhaps <c>:column</c>, at the end; the path is as short as it
    /// can be, so a drive letter's colon, followed by a separator rather than digits, stays in it.
    /// </summary>
    [GeneratedRegex("^(?<path>.+?):(?<line>[0-9]+)(?::(?<column>[0-9]+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex PositionSuffix();
}
