using System.Collections.Concurrent;
using System.Diagnostics;
using Oire.Punctum.Engine.Workspaces;

namespace Oire.Punctum.Engine.Tests.Workspaces;

/// <summary>
/// Keeps the batches a watch raises, and waits for them within a bounded time rather than for a
/// fixed one, so the tests neither flake on a slow machine nor wait longer than they must.
/// </summary>
internal sealed class WatchRecorder: IDisposable {
    /// <summary>The longest a wait for a batch lasts: well past a batch's longest, for a slow CI machine.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long nothing more must arrive before the batches are taken as all there is: several of the
    /// watch's quiet periods.
    /// </summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    private readonly ConcurrentQueue<IReadOnlyList<WorkspaceChange>> batches = new();
    private readonly IWorkspaceWatch watch;
    private long lastBatch = Stopwatch.GetTimestamp();

    public WatchRecorder(IWorkspaceWatch watch) {
        this.watch = watch;
        watch.Changed += OnChanged;
    }

    /// <summary>The batches raised so far, in order.</summary>
    public IReadOnlyList<IReadOnlyList<WorkspaceChange>> Batches => [.. batches];

    /// <summary>Every change raised so far, across batches.</summary>
    public IReadOnlyList<WorkspaceChange> Changes => [.. batches.SelectMany(batch => batch)];

    /// <summary>Whether every batch was raised on a thread pool thread.</summary>
    public bool AllOnThreadPool { get; private set; } = true;

    /// <summary>
    /// Waits until a change names <paramref name="path"/>, then until nothing more arrives for
    /// <see cref="Settle"/>, and gives every change naming it, as its old or new path.
    /// </summary>
    public async Task<IReadOnlyList<WorkspaceChange>> WaitForAsync(string path, CancellationToken cancellationToken) {
        await WaitUntilAsync(() => Changes.Any(change => Names(change, path)), cancellationToken);
        await SettleAsync(cancellationToken);
        return [.. Changes.Where(change => Names(change, path))];
    }

    /// <summary>Waits until <paramref name="condition"/> holds, failing the test past <see cref="Timeout"/>.</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken) {
        var started = Stopwatch.GetTimestamp();
        while (!condition()) {
            if (Stopwatch.GetElapsedTime(started) > Timeout) {
                Assert.Fail($"The watch didn't report the change within {Timeout.TotalSeconds} seconds.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        }
    }

    /// <summary>Waits until no batch has arrived for <see cref="Settle"/>.</summary>
    public async Task SettleAsync(CancellationToken cancellationToken) {
        while (Stopwatch.GetElapsedTime(Interlocked.Read(ref lastBatch)) < Settle) {
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }

    public void Dispose() => watch.Changed -= OnChanged;

    private static bool Names(WorkspaceChange change, string path) =>
        String.Equals(change.Path, path, StringComparison.Ordinal)
            || String.Equals(change.OldPath, path, StringComparison.Ordinal);

    private void OnChanged(object? sender, WorkspaceChangesEventArgs e) {
        if (!Thread.CurrentThread.IsThreadPoolThread) {
            AllOnThreadPool = false;
        }

        batches.Enqueue(e.Changes);
        Interlocked.Exchange(ref lastBatch, Stopwatch.GetTimestamp());
    }
}
