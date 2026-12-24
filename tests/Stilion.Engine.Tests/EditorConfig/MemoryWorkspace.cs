using System.Text;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.EditorConfig;

/// <summary>
/// A workspace of files held in memory, with Linux-style paths from <c>/</c>, for the
/// <c>.editorconfig</c> search and the ignore rules: it reads files, says what a path is, and splits
/// paths, and nothing else.
/// </summary>
internal sealed class MemoryWorkspace: IWorkspace {
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal);
    private readonly HashSet<string> unreadable = new(StringComparer.Ordinal);

    /// <summary>Every path read, in order.</summary>
    public List<string> Reads { get; } = [];

    public WorkspaceKind Kind => WorkspaceKind.Local;

    /// <summary>How its paths compare: letter case counts, unless a test says otherwise.</summary>
    public StringComparison PathComparison { get; init; } = StringComparison.Ordinal;

    public string DisplayName => "memory";

    public string Root => "/";

    /// <summary>Puts a file with <paramref name="text"/>, in UTF-8, at <paramref name="path"/>.</summary>
    public MemoryWorkspace With(string path, string text) => With(path, Encoding.UTF8.GetBytes(text));

    /// <summary>Puts a file with <paramref name="bytes"/> at <paramref name="path"/>.</summary>
    public MemoryWorkspace With(string path, byte[] bytes) {
        files[path] = bytes;
        return this;
    }

    /// <summary>Makes reading <paramref name="path"/> fail with access denied.</summary>
    public MemoryWorkspace Unreadable(string path) {
        unreadable.Add(path);
        return this;
    }

    public string Combine(string folder, string name) => folder.EndsWith('/') ? folder + name : folder + "/" + name;

    public string? GetParent(string path) {
        if (path == "/") {
            return null;
        }

        var slash = path.TrimEnd('/').LastIndexOf('/');
        return slash <= 0 ? "/" : path[..slash];
    }

    public string GetName(string path) {
        var trimmed = path.TrimEnd('/');
        return trimmed.Length == 0 ? path : trimmed[(trimmed.LastIndexOf('/') + 1)..];
    }

    public string GetRelativePath(string path) => throw new NotSupportedException();

    public bool IsUnder(string path, string folder) => throw new NotSupportedException();

    public Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken, IProgress<long>? progress = null) {
        cancellationToken.ThrowIfCancellationRequested();
        Reads.Add(path);
        if (unreadable.Contains(path)) {
            throw new WorkspaceException(WorkspaceError.AccessDenied, path, $"{path} can't be read in this test.");
        }

        return files.TryGetValue(path, out var bytes)
            ? Task.FromResult(bytes)
            : throw new WorkspaceException(WorkspaceError.NotFound, path, $"{path} isn't there.");
    }

    public Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>A file it holds, a folder one of its files is in, or null.</summary>
    public Task<WorkspaceFileInfo?> GetInfoAsync(string path, CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        if (files.TryGetValue(path, out var bytes)) {
            return Task.FromResult<WorkspaceFileInfo?>(
                new WorkspaceFileInfo(path, WorkspaceEntryKind.File, bytes.Length, DateTimeOffset.UnixEpoch)
            );
        }

        var folder = path.EndsWith('/') ? path : path + "/";
        return Task.FromResult(
            files.Keys.Any(file => file.StartsWith(folder, StringComparison.Ordinal))
                ? new WorkspaceFileInfo(path, WorkspaceEntryKind.Folder, 0, DateTimeOffset.UnixEpoch)
                : null
        );
    }

    public Task<IReadOnlyList<WorkspaceEntry>> ListAsync(string folder, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task CreateFileAsync(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task RenameAsync(string path, string newPath, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task DeleteAsync(string path, DeleteMode mode, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public IWorkspaceWatch Watch(string folder, bool includeSubfolders) => throw new NotSupportedException();

    public IAsyncEnumerable<SearchBatch> SearchAsync(
        SearchQuery query,
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) => throw new NotSupportedException();

    public IAsyncEnumerable<IReadOnlyList<string>> ListFilesAsync(
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
