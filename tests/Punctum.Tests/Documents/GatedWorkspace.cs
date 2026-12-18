using Oire.Punctum.Engine.Workspaces;

namespace Oire.Punctum.Tests.Documents;

/// <summary>
/// A <see cref="LocalWorkspace"/> whose reads wait for <see cref="Release"/>, so a test can see what
/// happens while a file takes long to open, and whose writes can be made to fail with an error of
/// its choosing.
/// </summary>
internal sealed class GatedWorkspace(string root): IWorkspace {
    private readonly LocalWorkspace inner = new(root);
    private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int readCount;

    /// <summary>How many reads have started.</summary>
    public int ReadCount => Volatile.Read(ref readCount);

    /// <summary>The error every write fails with, or null to write.</summary>
    public WorkspaceError? WriteError { get; set; }

    /// <summary>Lets every read waiting, and every read to come, go on.</summary>
    public void Release() => gate.TrySetResult();

    public WorkspaceKind Kind => inner.Kind;

    public string DisplayName => inner.DisplayName;

    public string Root => inner.Root;

    public string Combine(string folder, string name) => inner.Combine(folder, name);

    public string? GetParent(string path) => inner.GetParent(path);

    public string GetName(string path) => inner.GetName(path);

    public string GetRelativePath(string path) => inner.GetRelativePath(path);

    public bool IsUnder(string path, string folder) => inner.IsUnder(path, folder);

    public async Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken) {
        Interlocked.Increment(ref readCount);
        await gate.Task.WaitAsync(cancellationToken);
        return await inner.ReadFileAsync(path, cancellationToken);
    }

    public Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        WriteError is { } error
            ? Task.FromException(new WorkspaceException(error, path, $"Writing {path} fails in this test."))
            : inner.WriteFileAsync(path, content, cancellationToken);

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

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
