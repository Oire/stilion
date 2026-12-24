using System.Threading.Channels;
using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Tests.Search;

/// <summary>One search a <see cref="SearchedWorkspace"/> was asked for, whose results the test gives.</summary>
/// <param name="query">What it was asked to search for.</param>
/// <param name="excludes">The exclude settings it was given.</param>
/// <param name="token">What stops it.</param>
internal sealed class SearchRun(SearchQuery query, IReadOnlyList<string> excludes, CancellationToken token) {
    private readonly Channel<SearchBatch> batches = Channel.CreateUnbounded<SearchBatch>();

    public SearchQuery Query => query;

    public IReadOnlyList<string> Excludes => excludes;

    /// <summary>Whether it was stopped.</summary>
    public bool IsCanceled => token.IsCancellationRequested;

    /// <summary>Finds <paramref name="count"/> matches in <paramref name="path"/>, on the lines from <paramref name="line"/> on.</summary>
    public void Find(string path, int count, int line = 1) => Find([
        new SearchFileResult(path, [
            .. Enumerable.Range(line, count).Select(at => new SearchMatch(path, at, 5, 3, $"    var x{at} = red;")),
        ]),
    ]);

    /// <summary>Finds <paramref name="files"/>, in one batch.</summary>
    public void Find(IReadOnlyList<SearchFileResult> files) => batches.Writer.TryWrite(new SearchBatch(files));

    /// <summary>Ends with a summary.</summary>
    public void End(int results, int files, bool isLimitReached = false) {
        batches.Writer.TryWrite(new SearchBatch([], new SearchSummary(results, files, isLimitReached, TimeSpan.Zero)));
        batches.Writer.Complete();
    }

    /// <summary>Fails with <paramref name="error"/>.</summary>
    public void Fail(Exception error) => batches.Writer.Complete(error);

    /// <summary>What the search gives, as the test finds it.</summary>
    internal IAsyncEnumerable<SearchBatch> ReadAsync() => batches.Reader.ReadAllAsync(token);
}
