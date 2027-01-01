using System.Diagnostics;
using System.Text.Json;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services.Configuration;
using Serilog;
using App = Oire.Stilion.Utils.Constants.App;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion.Measuring;

/// <summary>
/// Measures search against its budget, run with <c>--measure-search --out &lt;file&gt;</c>: it makes a
/// <see cref="SampleProject"/> in the temporary folder, and times each <see cref="SearchKind"/> in it, to its first
/// result and to its end, and listing the files for Quick Open, through <see cref="LocalWorkspace"/> as the app does,
/// with the default exclude settings. The project is deleted at the end, after a failure too.
/// </summary>
/// <remarks>It opens no window and needs neither the GUI thread nor its event loop.</remarks>
internal static class SearchMeasurer {
    /// <summary>How many source files the budget's project has.</summary>
    private const int BudgetFileCount = 10_000;

    /// <summary>How many times each search, and the listing, is timed.</summary>
    private const int BudgetRunCount = 10;

    /// <summary>How often deleting the project is tried: another program may be reading one of its files.</summary>
    private const int DeleteAttempts = 10;

    private static readonly TimeSpan DeleteWait = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Measures against the budget and writes the measurements as JSON to <paramref name="outputPath"/>, or what failed
    /// to <paramref name="failureFile"/>.
    /// </summary>
    /// <param name="outputPath">The JSON file; its folder is created if needed. Null or empty fails the run.</param>
    /// <param name="failureFile">
    /// Where to write what failed. It's deleted first, so it exists only after a failed run.
    /// </param>
    /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.Error"/> when the run failed.</returns>
    public static Task<int> RunAsync(string? outputPath, string failureFile) =>
        RunAsync(BudgetFileCount, BudgetRunCount, outputPath, failureFile, Path.GetTempPath(), new RipgrepLocator());

    /// <summary>
    /// <see cref="RunAsync(String?, String)"/> with <paramref name="runCount"/> runs in a project of
    /// <paramref name="fileCount"/> files, made in <paramref name="temporaryFolder"/> and searched with the ripgrep
    /// <paramref name="ripgrep"/> finds.
    /// </summary>
    internal static async Task<int> RunAsync(
        int fileCount,
        int runCount,
        string? outputPath,
        string failureFile,
        string temporaryFolder,
        RipgrepLocator ripgrep
    ) {
        ArgumentException.ThrowIfNullOrEmpty(failureFile);
        ArgumentException.ThrowIfNullOrEmpty(temporaryFolder);
        ArgumentNullException.ThrowIfNull(ripgrep);

        File.Delete(failureFile);
        try {
            if (String.IsNullOrEmpty(outputPath)) {
                throw new ArgumentException(
                    $"{CommandLine.MeasureSearch} needs {CommandLine.Out} and the file to write the measurements to.",
                    nameof(outputPath)
                );
            }

            var project = Path.Combine(temporaryFolder, $"{App.CommandName}-search-{Guid.NewGuid():N}");
            SearchMeasurements measurements;
            try {
                SampleProject.Create(project, fileCount);
                measurements = await MeasureAsync(project, fileCount, runCount, ripgrep).ConfigureAwait(false);
            } finally {
                await DeleteAsync(project).ConfigureAwait(false);
            }

            var path = Path.GetFullPath(outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, ToJson(measurements)).ConfigureAwait(false);
            return ExitCode.Success;
        } catch (Exception ex) {
            // The published executable has no console: the failure file is where it reports.
            await File.WriteAllTextAsync(failureFile, $"Measuring search failed: {ex}").ConfigureAwait(false);
            return ExitCode.Error;
        }
    }

    /// <summary>
    /// Measures in <paramref name="project"/>, a <see cref="SampleProject"/> of <paramref name="fileCount"/> files.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The searches don't look into the files they should, so their timings would say nothing.
    /// </exception>
    internal static async Task<SearchMeasurements> MeasureAsync(
        string project,
        int fileCount,
        int runCount,
        RipgrepLocator ripgrep
    ) {
        ArgumentOutOfRangeException.ThrowIfLessThan(runCount, 1);

        var measuredAt = DateTimeOffset.Now;
        List<string> problems = [];
        LocalWorkspace workspace = new(project, ripgrep: ripgrep, onProblem: problem => {
            lock (problems) {
                problems.Add(problem);
            }
        });
        await using (workspace.ConfigureAwait(false)) {
            List<SearchTimings> searches = [];
            foreach (var kind in Enum.GetValues<SearchKind>()) {
                searches.Add(await MeasureSearchAsync(workspace, kind, runCount).ConfigureAwait(false));
            }

            var listing = await MeasureListingAsync(workspace, fileCount, runCount).ConfigureAwait(false);
            if (problems.Count > 0) {
                throw new InvalidOperationException($"Search went on without something: {String.Join(' ', problems)}");
            }

            return new SearchMeasurements(
                measuredAt,
                RunEnvironment.Processor,
                RunEnvironment.Windows,
                RunEnvironment.Runtime,
                RunEnvironment.IsNativeAot,
                RunEnvironment.IsDebugBuild,
                ripgrep.Locate().Path!,
                fileCount,
                searches,
                listing
            );
        }
    }

    /// <summary>The measurements as JSON, through <see cref="MeasurementsJsonContext"/>.</summary>
    public static string ToJson(SearchMeasurements measurements) =>
        JsonSerializer.Serialize(measurements, MeasurementsJsonContext.Default.SearchMeasurements);

    /// <summary>The measurements in <paramref name="json"/>, through <see cref="MeasurementsJsonContext"/>.</summary>
    public static SearchMeasurements FromJson(string json) =>
        JsonSerializer.Deserialize(json, MeasurementsJsonContext.Default.SearchMeasurements)
        ?? throw new JsonException("The JSON holds no measurements.");

    /// <summary>What is searched for, all of it in <c>SampleSources</c> but the rare word.</summary>
    private static SearchQuery GetQuery(SearchKind kind) => kind switch {
        SearchKind.CommonWord => new("return"),
        SearchKind.RareWord => new(SampleProject.RareWord),
        SearchKind.RegularExpression => new(@"const \w+ = \d+") { IsRegularExpression = true },
        SearchKind.CaseSensitiveWholeWord => new("Task") { MatchCase = true, WholeWord = true },
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static async Task<SearchTimings> MeasureSearchAsync(LocalWorkspace workspace, SearchKind kind, int runCount) {
        var query = GetQuery(kind);
        List<double> firstResults = new(runCount);
        List<double> ends = new(runCount);
        SearchSummary? expected = null;
        for (var run = 0; run < runCount; run++) {
            double? firstResult = null;
            SearchSummary? summary = null;
            var started = Stopwatch.GetTimestamp();
            var batches = workspace.SearchAsync(query, FilesSettings.DefaultExcludes, CancellationToken.None);
            await foreach (var batch in batches.ConfigureAwait(false)) {
                if (batch.Files.Count > 0) {
                    firstResult ??= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                }

                summary = batch.Summary;
            }

            var end = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (firstResult is not { } first || summary is null) {
                throw new InvalidOperationException($"The search for \"{query.Text}\" found nothing.");
            }

            expected ??= summary;
            if (summary.ResultCount != expected.ResultCount || kind == SearchKind.RareWord && summary.ResultCount != 1) {
                throw new InvalidOperationException(
                    $"The search for \"{query.Text}\" gave {summary.ResultCount} results in run {run + 1}, not "
                    + $"{(kind == SearchKind.RareWord ? 1 : expected.ResultCount)}."
                );
            }

            firstResults.Add(first);
            ends.Add(end);
        }

        return new SearchTimings(kind, query.Text, expected!.ResultCount, expected.IsLimitReached, firstResults, ends);
    }

    private static async Task<IReadOnlyList<double>> MeasureListingAsync(LocalWorkspace workspace, int fileCount, int runCount) {
        List<double> timings = new(runCount);
        for (var run = 0; run < runCount; run++) {
            var listed = 0;
            var started = Stopwatch.GetTimestamp();
            var batches = workspace.ListFilesAsync(FilesSettings.DefaultExcludes, CancellationToken.None);
            await foreach (var batch in batches.ConfigureAwait(false)) {
                listed += batch.Count;
            }

            timings.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            // The source files and .gitignore, without the hidden folder's.
            if (listed != fileCount + 1) {
                throw new InvalidOperationException($"The project lists {listed} files, not {fileCount + 1}.");
            }
        }

        return timings;
    }

    /// <summary>Deletes the project; one that can't be deleted stays in the temporary folder, which is logged.</summary>
    private static async Task DeleteAsync(string project) {
        for (var attempt = 1; Directory.Exists(project); attempt++) {
            try {
                Directory.Delete(project, recursive: true);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                if (attempt == DeleteAttempts) {
                    Log.Warning(ex, "Measuring: unable to delete the sample project {Project}", project);
                    return;
                }

                await Task.Delay(DeleteWait).ConfigureAwait(false);
            }
        }
    }
}
