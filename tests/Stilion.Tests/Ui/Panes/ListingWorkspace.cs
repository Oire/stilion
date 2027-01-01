using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// A <see cref="LocalWorkspace"/> that keeps every folder listed, so a test sees when the explorer
/// asks for one, and can make the listing of a folder fail with an error of its choosing.
/// </summary>
internal sealed class ListingWorkspace(string root): IWorkspace {
    private readonly LocalWorkspace inner = new(root);
    private readonly List<string> listed = [];

    /// <summary>Every folder listed, in order.</summary>
    public IReadOnlyList<string> Listed {
        get {
            lock (listed) {
                return [.. listed];
            }
        }
    }

    /// <summary>The folder whose listing fails, and the error it fails with; null for none.</summary>
    public (string Folder, WorkspaceError Error)? Failing { get; set; }

    public WorkspaceKind Kind => inner.Kind;

    public StringComparison PathComparison => inner.PathComparison;

    public string DisplayName => inner.DisplayName;

    public string Root => inner.Root;

    public string Combine(string folder, string name) => inner.Combine(folder, name);

    public string? GetParent(string path) => inner.GetParent(path);

    public string GetName(string path) => inner.GetName(path);

    public string GetRelativePath(string path) => inner.GetRelativePath(path);

    public bool IsUnder(string path, string folder) => inner.IsUnder(path, folder);

    public Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken, IProgress<long>? progress = null) =>
        inner.ReadFileAsync(path, cancellationToken, progress);

    public Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        inner.WriteFileAsync(path, content, cancellationToken);

    public Task<WorkspaceFileInfo?> GetInfoAsync(string path, CancellationToken cancellationToken) =>
        inner.GetInfoAsync(path, cancellationToken);

    public Task<IReadOnlyList<WorkspaceEntry>> ListAsync(string folder, CancellationToken cancellationToken) {
        lock (listed) {
            listed.Add(folder);
        }

        if (Failing is { } failing && String.Equals(failing.Folder, folder, StringComparison.OrdinalIgnoreCase)) {
            throw new WorkspaceException(failing.Error, folder, $"Listing {folder} fails in this test.");
        }

        return inner.ListAsync(folder, cancellationToken);
    }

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
