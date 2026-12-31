using System.Diagnostics;

namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// A <see cref="LocalWorkspace"/>'s watch of a folder, and everything under it or its own entries
/// alone, on <see cref="FileSystemWatcher"/>: through <c>ReadDirectoryChangesW</c> on Windows, inotify
/// on Linux (one inotify watch for the folder alone, one more for each folder under it otherwise).
/// </summary>
/// <remarks>
/// A batch closes once <see cref="QuietPeriod"/> passes with nothing heard, or
/// <see cref="LongestBatch"/> after its first event while things keep changing, so a save, whose
/// temporary file is created, written and renamed within moments, arrives whole; one that takes longer, on a
/// slow disk, spans two batches, and <see cref="WorkspaceChangeBatch"/> tells it as the same. A watcher error,
/// its buffer overflowing above all, makes the batch one rescan of the folder.
/// </remarks>
internal sealed class LocalWorkspaceWatch: IWorkspaceWatch {
    /// <summary>How long a batch waits for more after the last event it heard.</summary>
    internal static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(100);

    /// <summary>The longest a batch gathers events while things keep changing.</summary>
    internal static readonly TimeSpan LongestBatch = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The watcher's buffer, in bytes: 64 KB, the most Windows allows on a network share, against
    /// overflows when many files change at once (the default, 8 KB, holds a few hundred events).
    /// </summary>
    private const int BufferSize = 64 * 1024;

    private readonly FileSystemWatcher watcher;
    private readonly Timer timer;
    private readonly WorkspaceChangeBatch batch;

    /// <summary>
    /// Guards <see cref="batch"/>, <see cref="batchStarted"/>, <see cref="timerSet"/>, <see cref="timer"/>
    /// and <see cref="disposed"/>.
    /// </summary>
    private readonly Lock state = new();

    /// <summary>Held while a batch is taken and raised, so batches are raised one at a time, in order.</summary>
    private readonly Lock raising = new();

    /// <summary>When the batch's first event was heard (<see cref="Stopwatch.GetTimestamp"/>).</summary>
    private long batchStarted;

    /// <summary>Whether a batch is open, its timer set.</summary>
    private bool timerSet;

    private volatile bool disposed;

    /// <summary>Starts watching <paramref name="folder"/>, which must be there.</summary>
    /// <param name="folder">The folder, a full path.</param>
    /// <param name="includeSubfolders">Whether to watch everything under the folder, or its own entries alone.</param>
    /// <exception cref="IOException">The watcher couldn't start (on Linux, inotify's limits reached).</exception>
    public LocalWorkspaceWatch(string folder, bool includeSubfolders) {
        Folder = folder;
        IncludesSubfolders = includeSubfolders;
        batch = new WorkspaceChangeBatch(folder);
        timer = new Timer(OnTimer, state: null, Timeout.Infinite, Timeout.Infinite);
        watcher = new FileSystemWatcher(folder) {
            IncludeSubdirectories = includeSubfolders,
            InternalBufferSize = BufferSize,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                | NotifyFilters.Size,
        };
        watcher.Created += (_, e) => Hear(WorkspaceChangeKind.Created, e.FullPath);
        watcher.Deleted += (_, e) => Hear(WorkspaceChangeKind.Deleted, e.FullPath);
        watcher.Changed += (_, e) => Hear(WorkspaceChangeKind.Changed, e.FullPath);
        watcher.Renamed += (_, e) => Hear(WorkspaceChangeKind.Renamed, e.FullPath, e.OldFullPath);
        watcher.Error += OnError;
        try {
            watcher.EnableRaisingEvents = true;
        } catch {
            watcher.Dispose();
            timer.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public string Folder { get; }

    /// <inheritdoc/>
    public bool IncludesSubfolders { get; }

    /// <inheritdoc/>
    public event EventHandler<WorkspaceChangesEventArgs>? Changed;

    /// <summary>Stops the watch. No batch is raised once this returns, except one already being raised.</summary>
    public void Dispose() {
        lock (state) {
            if (disposed) {
                return;
            }

            disposed = true;
            timer.Dispose();
        }

        watcher.Dispose();
    }

    /// <summary>
    /// The watcher failed: its buffer overflowed, and events were lost, or it can't watch any more
    /// (the folder gone, a share disconnected). The batch becomes one rescan of the folder.
    /// </summary>
    internal void OnError(object? sender, ErrorEventArgs e) {
        lock (state) {
            if (disposed) {
                return;
            }

            batch.Rescan();
            Schedule();
        }
    }

    private void Hear(WorkspaceChangeKind kind, string path, string? oldPath = null) {
        lock (state) {
            if (disposed) {
                return;
            }

            batch.Add(kind, path, oldPath);
            Schedule();
        }
    }

    /// <summary>Sets the timer for the batch's close after an event; called under <see cref="state"/>.</summary>
    private void Schedule() {
        var now = Stopwatch.GetTimestamp();
        if (!timerSet) {
            batchStarted = now;
            timerSet = true;
        }

        var left = LongestBatch - Stopwatch.GetElapsedTime(batchStarted, now);
        var due = left < QuietPeriod ? left : QuietPeriod;
        timer.Change(due > TimeSpan.Zero ? due : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    private void OnTimer(object? unused) {
        lock (raising) {
            IReadOnlyList<WorkspaceChange> changes;
            lock (state) {
                // An event heard as the timer fired set it again; that batch is taken now, and the
                // timer then finds nothing.
                timerSet = false;
                if (disposed || !batch.HasEvents) {
                    return;
                }

                changes = batch.Take();
            }

            if (changes.Count > 0 && !disposed) {
                Changed?.Invoke(this, new WorkspaceChangesEventArgs(changes));
            }
        }
    }
}
