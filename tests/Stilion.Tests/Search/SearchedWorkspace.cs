using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// A <see cref="LocalWorkspace"/> whose searches find what the test says, when it says so (<see cref="SearchRun"/>), and, if it
/// asks for that, whose files are those it says (<see cref="FileListRun"/>).
/// </summary>
internal sealed class SearchedWorkspace(string root): IWorkspace {
    private readonly LocalWorkspace inner = new(root);
    private readonly List<SearchRun> runs = [];
    private readonly List<FileListRun> lists = [];

    /// <summary>Every search asked for, in order.</summary>
    public IReadOnlyList<SearchRun> Runs {
        get {
            lock (runs) {
                return [.. runs];
            }
        }
    }

    /// <summary>Whether the test gives the files listed (<see cref="Lists"/>), rather than ripgrep.</summary>
    public bool GivesLists { get; init; }

    /// <summary>Every listing asked for, in order, when the test gives them.</summary>
    public IReadOnlyList<FileListRun> Lists {
        get {
            lock (runs) {
                return [.. lists];
            }
        }
    }

    public WorkspaceKind Kind => inner.Kind;

    public StringComparison PathComparison => inner.PathComparison;

    public string DisplayName => inner.DisplayName;

    public string Root => inner.Root;

    public string Combine(string folder, string name) => inner.Combine(folder, name);

    public string? GetParent(string path) => inner.GetParent(path);

    public string GetName(string path) => inner.GetName(path);

    public string GetRelativePath(string path) => inner.GetRelativePath(path);

    public bool IsUnder(string path, string folder) => inner.IsUnder(path, folder);

    /// <summary>What reading a file waits for, given its name; null for nothing.</summary>
    public Func<string, Task>? BeforeRead { get; set; }

    public async Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken, IProgress<long>? progress = null) {
        if (BeforeRead is { } wait) {
            await wait(inner.GetName(path));
        }

        return await inner.ReadFileAsync(path, cancellationToken, progress);
    }

    public Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        inner.WriteFileAsync(path, content, cancellationToken);

    public Task<WorkspaceFileInfo?> GetInfoAsync(string path, CancellationToken cancellationToken) =>
        inner.GetInfoAsync(path, cancellationToken);

    public Task<IReadOnlyList<WorkspaceEntry>> ListAsync(string folder, CancellationToken cancellationToken) =>
        inner.ListAsync(folder, cancellationToken);

    public Task CreateFileAsync(string path, CancellationToken cancellationToken) =>
        inner.CreateFileAsync(path, cancellationToken);

    public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken) =>
        inner.CreateDirectoryAsync(path, cancellationToken);

    public Task RenameAsync(string path, string newPath, CancellationToken cancellationToken) =>
        inner.RenameAsync(path, newPath, cancellationToken);

    public Task DeleteAsync(string path, DeleteMode mode, CancellationToken cancellationToken) =>
        inner.DeleteAsync(path, mode, cancellationToken);

    public IWorkspaceWatch Watch(string folder, bool includeSubfolders) => inner.Watch(folder, includeSubfolders);

    public IAsyncEnumerable<SearchBatch> SearchAsync(
        SearchQuery query,
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) {
        SearchRun run = new(query, excludes, cancellationToken);
        lock (runs) {
            runs.Add(run);
        }

        return run.ReadAsync();
    }

    public IAsyncEnumerable<IReadOnlyList<string>> ListFilesAsync(
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) {
        if (!GivesLists) {
            return inner.ListFilesAsync(excludes, cancellationToken);
        }

        FileListRun list = new(excludes, cancellationToken);
        lock (runs) {
            lists.Add(list);
        }

        return list.ReadAsync();
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
