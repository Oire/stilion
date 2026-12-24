using System.Threading.Channels;

namespace Oire.Stilion.Tests.Search;

/// <summary>One listing a <see cref="SearchedWorkspace"/> was asked for, whose files the test gives.</summary>
/// <param name="excludes">The exclude settings it was given.</param>
/// <param name="token">What stops it.</param>
internal sealed class FileListRun(IReadOnlyList<string> excludes, CancellationToken token) {
    private readonly Channel<IReadOnlyList<string>> batches = Channel.CreateUnbounded<IReadOnlyList<string>>();

    public IReadOnlyList<string> Excludes => excludes;

    /// <summary>Whether it was stopped.</summary>
    public bool IsCanceled => token.IsCancellationRequested;

    /// <summary>Finds the files at <paramref name="paths"/>, in one batch.</summary>
    public void Find(params string[] paths) => batches.Writer.TryWrite(paths);

    /// <summary>Finds the files at <paramref name="paths"/>, and ends.</summary>
    public void End(params string[] paths) {
        if (paths.Length > 0) {
            Find(paths);
        }

        batches.Writer.Complete();
    }

    /// <summary>Fails with <paramref name="error"/>.</summary>
    public void Fail(Exception error) => batches.Writer.Complete(error);

    /// <summary>What the listing gives, as the test finds it.</summary>
    internal IAsyncEnumerable<IReadOnlyList<string>> ReadAsync() => batches.Reader.ReadAllAsync(token);
}
