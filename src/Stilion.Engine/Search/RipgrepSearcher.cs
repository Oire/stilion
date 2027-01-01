using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Oire.Stilion.Engine.Ignoring;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// Searches a folder's files, or lists them, with ripgrep, a process for each search. Both are of the files that
/// <c>.gitignore</c> and the other files ripgrep reads don't hide, the hidden ones included, but for <c>.git</c>.
/// Canceling, or leaving the results before their end, stops ripgrep.
/// </summary>
/// <param name="executable">ripgrep's full path, as <see cref="RipgrepLocator"/> found it.</param>
/// <param name="ignoreCase">
/// Whether the searched files' names are the same in upper and lower case, as on Windows: the patterns are matched so.
/// </param>
/// <param name="onProblem">
/// Told, for the log, of what the search went on without: a file ripgrep couldn't read, a line of its output that
/// couldn't be, or an exclude of the settings that isn't a pattern to ripgrep. It may be called on any thread.
/// </param>
public sealed class RipgrepSearcher(string executable, bool ignoreCase, Action<string> onProblem) {
    /// <summary>The most matches a search gives; it stops there.</summary>
    public const int ResultLimit = 20_000;

    /// <summary>The most matches in a batch.</summary>
    internal const int BatchSize = 200;

    /// <summary>The most paths in a batch: a project has far more files than a search shows matches.</summary>
    internal const int FileBatchSize = 1_000;

    /// <summary>
    /// How long a batch waits for more after its first match or file: 50 ms, unless a test asks for something else.
    /// </summary>
    internal TimeSpan BatchInterval { get; init; } = TimeSpan.FromMilliseconds(50);

    private readonly RipgrepRunner runner = new(executable, onProblem);

    /// <summary>Searches the files in <paramref name="root"/>.</summary>
    /// <param name="root">The folder's full path.</param>
    /// <param name="query">What to search for; its text isn't empty.</param>
    /// <param name="excludes">
    /// The patterns of the files the settings leave out, beside the query's own. One ripgrep can't read is ignored, as
    /// the explorer does; one of the query's stops the search.
    /// </param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>
    /// The matches as they're found, the first of them at once, the files' paths relative to <paramref name="root"/>, then
    /// a batch with no files and the summary.
    /// </returns>
    /// <exception cref="SearchException">
    /// ripgrep refused the search, as for a bad regular expression or file pattern.
    /// </exception>
    /// <exception cref="IOException">ripgrep didn't start, or didn't get to its end.</exception>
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
        var asked = query with {
            Exclude = [.. query.Exclude, .. negated.Select(pattern => pattern.TrimStart()[1..])],
        };

        SearchExcludes settings = new(excludes, ignoreCase);
        var isInRepository = IsInRepository(root);
        var resultCount = 0;
        var fileCount = 0;
        string? lastPath = null;
        var batches = runner.RunAsync<SearchMatch>(
            root,
            settings.Globs,
            readable => RipgrepArguments.ForSearch(asked, includes, readable, ignoreCase, isInRepository),
            (output, writer, token) => ReadMatchesAsync(output, includes, settings, writer, token),
            // The user waits for the first match, which may be the only one for a while.
            new SearchBatcher(BatchSize, BatchInterval, firstAtOnce: true),
            cancellationToken
        );
        // Leaving it at the limit stops ripgrep, before the summary goes.
        await foreach (var batch in batches.ConfigureAwait(false)) {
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

        yield return new([], new(resultCount, fileCount, resultCount == ResultLimit));
    }

    /// <summary>
    /// Lists the files a search in <paramref name="root"/> looks into, and those too large for one, in no particular
    /// order.
    /// </summary>
    /// <param name="root">The folder's full path.</param>
    /// <param name="excludes">
    /// The patterns of the files the settings leave out. One ripgrep can't read is ignored, as the explorer does.
    /// </param>
    /// <param name="cancellationToken">Stops the listing.</param>
    /// <returns>The files' paths as they're found, relative to <paramref name="root"/>.</returns>
    /// <exception cref="SearchException">ripgrep refused its arguments, as one of another version may.</exception>
    /// <exception cref="IOException">ripgrep didn't start, or didn't get to its end.</exception>
    public IAsyncEnumerable<IReadOnlyList<string>> ListFilesAsync(
        string root,
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken = default
    ) {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(excludes);

        SearchExcludes settings = new(excludes, ignoreCase);
        var isInRepository = IsInRepository(root);
        return runner.RunAsync<string>(
            root,
            settings.Globs,
            readable => RipgrepArguments.ForFiles(readable, ignoreCase, isInRepository),
            (output, writer, token) => ReadPathsAsync(output, settings, writer, token),
            // One file alone is nothing to choose from, and Quick Open would show it for as long as it waits between lists.
            new SearchBatcher(FileBatchSize, BatchInterval, firstAtOnce: false),
            cancellationToken
        );
    }

    /// <summary>
    /// Whether <paramref name="folder"/>, or one above it, has <c>.git</c>, a folder or a file, as
    /// <see cref="IgnoreRules"/> finds the repository for the explorer.
    /// </summary>
    private static bool IsInRepository(string folder) {
        for (var current = folder; current is not null; current = Path.GetDirectoryName(current)) {
            if (Path.Exists(Path.Combine(current, IgnoreRules.GitFolderName))) {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reads the matches in the files <paramref name="includes"/> and <paramref name="excludes"/> allow into
    /// <paramref name="writer"/>.
    /// </summary>
    /// <returns>Whether ripgrep searched to the end, which it says.</returns>
    private async Task<bool?> ReadMatchesAsync(
        Stream output,
        SearchIncludes includes,
        SearchExcludes excludes,
        ChannelWriter<SearchMatch> writer,
        CancellationToken cancellationToken
    ) {
        var isComplete = false;
        var results = RipgrepJsonParser.ParseAsync(
            output,
            exception => onProblem($"A line of ripgrep's output was left out: {exception.Message}"),
            () => isComplete = true,
            cancellationToken
        );
        await foreach (var result in results.ConfigureAwait(false)) {
            if (!includes.Matches(result.Path) || !excludes.Allows(result.Path)) {
                continue;
            }

            foreach (var match in result.Matches) {
                await writer.WriteAsync(match, cancellationToken).ConfigureAwait(false);
            }
        }

        return isComplete;
    }

    /// <summary>Reads the paths <paramref name="excludes"/> allow into <paramref name="writer"/>.</summary>
    /// <returns>Null: a list of files doesn't say where it ends.</returns>
    private static async Task<bool?> ReadPathsAsync(
        Stream output,
        SearchExcludes excludes,
        ChannelWriter<string> writer,
        CancellationToken cancellationToken
    ) {
        await foreach (var path in RipgrepPathParser.ParseAsync(output, cancellationToken).ConfigureAwait(false)) {
            if (excludes.Allows(path)) {
                await writer.WriteAsync(path, cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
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
