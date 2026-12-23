using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>A Recycle Bin that keeps the paths it was given, and deletes each for good to stand in for the move.</summary>
internal sealed class RecordingRecycleBin: IRecycleBin {
    private readonly List<string> recycled = [];

    public IReadOnlyList<string> Recycled => recycled;

    public Task RecycleAsync(string path, CancellationToken cancellationToken) {
        recycled.Add(path);
        if (Directory.Exists(path)) {
            Directory.Delete(path, recursive: true);
        } else {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }
}
