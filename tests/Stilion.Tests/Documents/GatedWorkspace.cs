using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Tests.Documents;

/// <summary>
/// A <see cref="LocalWorkspace"/> whose reads wait for <see cref="Release"/>, so a test can see what
/// happens while a file takes long to open, and whose writes can be made to fail with an error of
/// its choosing, or to wait (<see cref="HoldWrites"/>), so a test can see what happens while a file
/// is written; reads of one file can be made to give back what they read only later
/// (<see cref="HoldReadsOf"/>), so a test can see what happens when what was read is old by then.
/// </summary>
internal sealed class GatedWorkspace(string root): IWorkspace {
    private readonly LocalWorkspace inner = new(root);
    private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int readCount;
    private int writeCount;
    private int heldReadCount;
    private int failedReadCount;
    private TaskCompletionSource? writeGate;
    private readonly Lock readHoldLock = new();
    private string? heldPath;
    private TaskCompletionSource? readGate;

    /// <summary>How many reads have started.</summary>
    public int ReadCount => Volatile.Read(ref readCount);

    /// <summary>What the last read that tells how far it has come tells, for a test to say so itself; null before one.</summary>
    public IProgress<long>? ReadProgress { get; private set; }

    /// <summary>How many writes have started.</summary>
    public int WriteCount => Volatile.Read(ref writeCount);

    /// <summary>The error every write fails with, or null to write.</summary>
    public WorkspaceError? WriteError { get; set; }

    /// <summary>What every write fails with, other than <see cref="WriteError"/>, or null to write.</summary>
    public Exception? WriteFailure { get; set; }

    /// <summary>What each write waits for once the file is written, or null for nothing.</summary>
    public Func<Task>? AfterWrite { get; set; }

    /// <summary>What every read fails with, once it's let go, or null to read.</summary>
    public Exception? ReadFailure { get; set; }

    /// <summary>The name of the only file whose reads fail with <see cref="ReadFailure"/>, or null for every file.</summary>
    public string? FailingFile { get; set; }

    /// <summary>How many reads failed with <see cref="ReadFailure"/>.</summary>
    public int FailedReadCount => Volatile.Read(ref failedReadCount);

    /// <summary>Makes every write to come wait for <see cref="ReleaseWrites"/>.</summary>
    public void HoldWrites() =>
        Volatile.Write(ref writeGate, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

    /// <summary>Lets every write waiting go on, and the writes to come write at once.</summary>
    public void ReleaseWrites() => Interlocked.Exchange(ref writeGate, null)?.TrySetResult();

    /// <summary>
    /// Makes every read of <paramref name="path"/> to come read the file, then wait for
    /// <see cref="ReleaseReads"/> before giving back what it read.
    /// </summary>
    public void HoldReadsOf(string path) {
        lock (readHoldLock) {
            heldPath = path;
            readGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>
    /// Lets the reads to come read at once, as a save's check of the file before writing it, while
    /// those <see cref="HoldReadsOf"/> holds already wait for <see cref="ReleaseReads"/> still.
    /// </summary>
    public void StopHoldingNewReads() {
        lock (readHoldLock) {
            heldPath = null;
        }
    }

    /// <summary>Lets every read held by <see cref="HoldReadsOf"/> give back what it read, and the reads to come read at once.</summary>
    public void ReleaseReads() {
        TaskCompletionSource? released;
        lock (readHoldLock) {
            released = readGate;
            heldPath = null;
            readGate = null;
        }

        released?.TrySetResult();
    }

    /// <summary>How many reads of the file <see cref="HoldReadsOf"/> holds have read it and wait.</summary>
    public int HeldReadCount => Volatile.Read(ref heldReadCount);

    /// <summary>Lets every read waiting, and every read to come, go on.</summary>
    public void Release() => gate.TrySetResult();

    public WorkspaceKind Kind => inner.Kind;

    public StringComparison PathComparison => inner.PathComparison;

    public string DisplayName => inner.DisplayName;

    public string Root => inner.Root;

    public string Combine(string folder, string name) => inner.Combine(folder, name);

    public string? GetParent(string path) => inner.GetParent(path);

    public string GetName(string path) => inner.GetName(path);

    public string GetRelativePath(string path) => inner.GetRelativePath(path);

    public bool IsUnder(string path, string folder) => inner.IsUnder(path, folder);

    public async Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken, IProgress<long>? progress = null) {
        // Not the .editorconfig files', which are read in between.
        ReadProgress = progress ?? ReadProgress;
        Interlocked.Increment(ref readCount);
        await gate.Task.WaitAsync(cancellationToken);
        if (ReadFailure is { } failure && (FailingFile is null || GetName(path) == FailingFile)) {
            Interlocked.Increment(ref failedReadCount);
            throw failure;
        }

        var bytes = await inner.ReadFileAsync(path, cancellationToken, progress);
        TaskCompletionSource? held;
        lock (readHoldLock) {
            held = String.Equals(heldPath, path, StringComparison.OrdinalIgnoreCase) ? readGate : null;
        }

        if (held is not null) {
            Interlocked.Increment(ref heldReadCount);
            await held.Task.WaitAsync(cancellationToken);
        }

        return bytes;
    }

    public async Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) {
        Interlocked.Increment(ref writeCount);
        if (Volatile.Read(ref writeGate) is { } held) {
            await held.Task.WaitAsync(cancellationToken);
        }

        if (WriteFailure is { } failure) {
            throw failure;
        }

        if (WriteError is { } error) {
            throw new WorkspaceException(error, path, $"Writing {path} fails in this test.");
        }

        await inner.WriteFileAsync(path, content, cancellationToken);
        if (AfterWrite is { } after) {
            await after();
        }
    }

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
