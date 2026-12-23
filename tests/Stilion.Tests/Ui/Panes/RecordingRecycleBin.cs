using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// A Recycle Bin for the explorer's tests, so they never touch the user's: it keeps the paths it was
/// given, and deletes each for good to stand in for the move, or fails with an error of the test's choosing.
/// </summary>
internal sealed class RecordingRecycleBin: IRecycleBin {
    private readonly List<string> recycled = [];

    /// <summary>Every path given, in order, those that failed included.</summary>
    public IReadOnlyList<string> Recycled {
        get {
            lock (recycled) {
                return [.. recycled];
            }
        }
    }

    /// <summary>The error every move fails with, leaving the item where it is; null to move it.</summary>
    public WorkspaceError? Failing { get; set; }

    public Task RecycleAsync(string path, CancellationToken cancellationToken) {
        lock (recycled) {
            recycled.Add(path);
        }

        if (Failing is { } error) {
            throw new WorkspaceException(error, path, $"Moving {path} to the Recycle Bin fails in this test.");
        }

        if (Directory.Exists(path)) {
            Directory.Delete(path, recursive: true);
        } else {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }
}
