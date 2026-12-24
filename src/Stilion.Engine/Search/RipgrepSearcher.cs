using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace Oire.Stilion.Engine.Search;

/// <summary>Searches a folder's files with ripgrep, a process for each search.</summary>
/// <param name="executable">ripgrep's full path, as <see cref="RipgrepLocator"/> found it.</param>
/// <param name="ignoreCase">
/// Whether the searched files' names are the same in upper and lower case, as on Windows: the patterns are matched so.
/// </param>
/// <param name="onProblem">
/// Told, for the log, of what the search went on without: a file ripgrep couldn't read, or a line of its output that
/// couldn't be. It may be called on any thread.
/// </param>
public sealed class RipgrepSearcher(string executable, bool ignoreCase, Action<string> onProblem) {
    /// <summary>The most matches a search gives; it stops there.</summary>
    public const int ResultLimit = 20_000;

    /// <summary>The most matches in a batch.</summary>
    internal const int BatchSize = 200;

    /// <summary>How many lines of ripgrep's messages are kept: it writes one for each file it can't read.</summary>
    internal const int MessageLimit = 50;

    /// <summary>How long a batch waits for more matches after its first.</summary>
    private static readonly TimeSpan BatchInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// How many matches wait for the reader of the batches before ripgrep's output is left unread, and ripgrep waits.
    /// </summary>
    private const int MatchesAhead = 1_000;

    /// <summary>What ripgrep's messages begin with.</summary>
    private const string MessagePrefix = "rg: ";

    /// <summary>What begins the line that says what is wrong with a regular expression, after it is shown.</summary>
    private const string PatternErrorPrefix = "error: ";

    /// <summary>
    /// Searches the files in <paramref name="root"/> that <c>.gitignore</c> and the other files ripgrep reads don't
    /// hide, the hidden ones included, but for <c>.git</c>. Canceling, or leaving the results before their end, stops
    /// ripgrep.
    /// </summary>
    /// <param name="root">The folder's full path.</param>
    /// <param name="query">What to search for; its text isn't empty.</param>
    /// <param name="excludes">The patterns of the files the settings leave out, beside the query's own.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>
    /// The matches as they're found, the files' paths relative to <paramref name="root"/>, then a batch with no files
    /// and the summary.
    /// </returns>
    /// <exception cref="SearchException">
    /// ripgrep refused the search, as for a bad regular expression, or didn't run.
    /// </exception>
    public async IAsyncEnumerable<SearchBatch> SearchAsync(
        string root,
        SearchQuery query,
        IReadOnlyList<string> excludes,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    ) {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(excludes);

        // ripgrep takes an include that starts with "!" for an exclude.
        var negated = query.Include.Where(pattern => pattern.TrimStart().StartsWith('!')).ToList();
        SearchIncludes includes = new(query.Include.Except(negated), ignoreCase);
        var arguments = RipgrepArguments.ForSearch(
            query,
            includes,
            [.. excludes, .. negated.Select(pattern => pattern.TrimStart()[1..])],
            ignoreCase
        );

        var elapsed = Stopwatch.StartNew();
        using var process = await StartAsync(root, arguments, cancellationToken).ConfigureAwait(false);
        using CancellationTokenSource stopping = new();
        var matches = Channel.CreateBounded<SearchMatch>(
            new BoundedChannelOptions(MatchesAhead) { SingleReader = true, SingleWriter = true }
        );
        // Both at once: ripgrep waits when either pipe is full.
        var reading = ReadMatchesAsync(process.StandardOutput.BaseStream, includes, matches.Writer, stopping.Token);
        var messages = ReadMessagesAsync(process.StandardError);
        var resultCount = 0;
        var fileCount = 0;
        string? lastPath = null;
        try {
            SearchBatcher batcher = new(BatchSize, BatchInterval);
            await foreach (
                var batch in batcher.BatchAsync(matches.Reader, cancellationToken).ConfigureAwait(false)
            ) {
                var files = GroupByFile(batch.Take(ResultLimit - resultCount));
                resultCount += files.Sum(file => file.Matches.Count);
                // ripgrep writes each file's matches together.
                fileCount += files.Count - (files[0].Path == lastPath ? 1 : 0);
                lastPath = files[^1].Path;
                yield return new(files);
                if (resultCount == ResultLimit) {
                    break;
                }
            }

            if (resultCount < ResultLimit) {
                var isComplete = await reading.ConfigureAwait(false);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                Report(await messages.ConfigureAwait(false), isComplete, process.ExitCode);
            }
        } finally {
            await StopAsync(process, stopping, Task.WhenAll(reading, messages)).ConfigureAwait(false);
        }

        yield return new([], new(resultCount, fileCount, resultCount == ResultLimit, elapsed.Elapsed));
    }

    private async Task<Process> StartAsync(
        string root,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    ) {
        ProcessStartInfo info = new(executable, arguments) {
            WorkingDirectory = root,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        try {
            // Starting a process takes long enough to be felt on the GUI thread.
            var process = await Task.Run(() => Process.Start(info), cancellationToken).ConfigureAwait(false)
                ?? throw new SearchException("ripgrep didn't start.");
            process.StandardInput.Close();
            return process;
        } catch (Win32Exception exception) {
            throw new SearchException($"ripgrep didn't start: {exception.Message}", exception);
        }
    }

    /// <summary>Reads ripgrep's standard output into <paramref name="writer"/>, and closes it at the end.</summary>
    /// <returns>Whether ripgrep searched to the end, rather than refused the search.</returns>
    private async Task<bool> ReadMatchesAsync(
        Stream output,
        SearchIncludes includes,
        ChannelWriter<SearchMatch> writer,
        CancellationToken cancellationToken
    ) {
        var isComplete = false;
        try {
            var results = RipgrepJsonParser.ParseAsync(
                output,
                exception => onProblem($"A line of ripgrep's output was left out: {exception.Message}"),
                () => isComplete = true,
                cancellationToken
            );
            await foreach (var result in results.ConfigureAwait(false)) {
                if (!includes.Matches(result.Path)) {
                    continue;
                }

                foreach (var match in result.Matches) {
                    await writer.WriteAsync(match, cancellationToken).ConfigureAwait(false);
                }
            }
        } finally {
            writer.Complete();
        }

        return isComplete;
    }

    /// <summary>Reads ripgrep's standard error to its end, and gives its first lines.</summary>
    private static async Task<IReadOnlyList<string>> ReadMessagesAsync(StreamReader error) {
        List<string> lines = [];
        while (await error.ReadLineAsync().ConfigureAwait(false) is { } line) {
            if (lines.Count < MessageLimit && line.Length > 0) {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>
    /// Tells of the files ripgrep couldn't read, or throws when it didn't search: its exit code is 2 for both.
    /// </summary>
    private void Report(IReadOnlyList<string> messages, bool isComplete, int exitCode) {
        if (!isComplete) {
            throw new SearchException(ReasonIn(messages) ?? $"ripgrep stopped with exit code {exitCode}.");
        }

        foreach (var message in messages) {
            onProblem(message);
        }
    }

    /// <summary>
    /// The one line that says why ripgrep refused the search. For a regular expression it writes "regex parse error:",
    /// the expression with a mark under the place, the reason after "error: ", and at times advice on its options; for
    /// anything else, the reason first.
    /// </summary>
    private static string? ReasonIn(IReadOnlyList<string> messages) {
        if (messages.LastOrDefault(line => line.StartsWith(PatternErrorPrefix, StringComparison.Ordinal)) is { } line) {
            return line[PatternErrorPrefix.Length..];
        }

        return messages is not [var first, ..] ? null
            : first.StartsWith(MessagePrefix, StringComparison.Ordinal) ? first[MessagePrefix.Length..]
            : first;
    }

    /// <summary>Stops ripgrep, when it still runs, and waits until nothing reads from it.</summary>
    private async Task StopAsync(Process process, CancellationTokenSource stopping, Task reading) {
        await stopping.CancelAsync().ConfigureAwait(false);
        if (!process.HasExited) {
            try {
                // Not on the thread of whoever canceled, which may be the GUI's: it looks through every process.
                await Task.Run(() => process.Kill(entireProcessTree: true)).ConfigureAwait(false);
            } catch (Exception exception) when (exception is Win32Exception or AggregateException) {
                // The readers would wait for it: they end when it does.
                onProblem($"ripgrep couldn't be stopped: {exception.Message}");
                return;
            }
        }

        // Its current folder can't be deleted on Windows until it's gone. A read can't be canceled there either; it ends
        // with the process.
        await process.WaitForExitAsync().ConfigureAwait(false);
        await reading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private static List<SearchFileResult> GroupByFile(IEnumerable<SearchMatch> matches) {
        List<SearchFileResult> files = [];
        List<SearchMatch> current = [];
        foreach (var match in matches) {
            if (current.Count == 0 || current[0].Path != match.Path) {
                current = [];
                files.Add(new(match.Path, current));
            }

            current.Add(match);
        }

        return files;
    }
}
