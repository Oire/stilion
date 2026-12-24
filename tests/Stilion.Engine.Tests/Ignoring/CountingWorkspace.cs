using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.Ignoring;

/// <summary>A workspace that passes everything to another and keeps the path of every file read.</summary>
internal sealed class CountingWorkspace(IWorkspace inner): IWorkspace {
    /// <summary>Every path read, in order.</summary>
    public List<string> Reads { get; } = [];

    public WorkspaceKind Kind => inner.Kind;

    public StringComparison PathComparison => inner.PathComparison;

    public string DisplayName => inner.DisplayName;

    public string Root => inner.Root;

    public string Combine(string folder, string name) => inner.Combine(folder, name);

    public string? GetParent(string path) => inner.GetParent(path);

    public string GetName(string path) => inner.GetName(path);

    public string GetRelativePath(string path) => inner.GetRelativePath(path);

    public bool IsUnder(string path, string folder) => inner.IsUnder(path, folder);

    public Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken, IProgress<long>? progress = null) {
        Reads.Add(path);
        return inner.ReadFileAsync(path, cancellationToken, progress);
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
    ) => inner.SearchAsync(query, excludes, cancellationToken);

    public IAsyncEnumerable<IReadOnlyList<string>> ListFilesAsync(
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) => inner.ListFilesAsync(excludes, cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
