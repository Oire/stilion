using AwesomeAssertions;
using Oire.Punctum.Engine.Workspaces;

namespace Oire.Punctum.Engine.Tests.Workspaces;

/// <summary>
/// The watch on the real file system, on Windows and Linux, whose watchers report the same
/// operations differently (<see cref="WorkspaceChangeBatchTests"/> feeds each way as it comes).
/// </summary>
public sealed class LocalWorkspaceWatchTests: IAsyncDisposable {
    /// <summary>A folder of this test's own, so no other file is ever touched.</summary>
    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "Punctum.Engine.Tests",
        nameof(LocalWorkspaceWatchTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly LocalWorkspace workspace;
    private readonly List<IDisposable> disposables = [];

    public LocalWorkspaceWatchTests() {
        Directory.CreateDirectory(root);
        workspace = new LocalWorkspace(root);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static WorkspaceChange Created(string path) => new(WorkspaceChangeKind.Created, path);

    private static WorkspaceChange Changed(string path) => new(WorkspaceChangeKind.Changed, path);

    private static WorkspaceChange Deleted(string path) => new(WorkspaceChangeKind.Deleted, path);

    private static WorkspaceChange Renamed(string oldPath, string path) =>
        new(WorkspaceChangeKind.Renamed, path, oldPath);

    public async ValueTask DisposeAsync() {
        for (var index = disposables.Count - 1; index >= 0; index--) {
            disposables[index].Dispose();
        }

        await workspace.DisposeAsync();
        if (Directory.Exists(root)) {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReportsACreatedFileOnce() {
        var (_, recorder) = Watch();
        var file = Path.Combine(root, "a.txt");

        await File.WriteAllTextAsync(file, "one", Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Created(file));
    }

    [Fact]
    public async Task ReportsAChangedFileOnce() {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch();

        await File.AppendAllTextAsync(file, "two", Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Changed(file));
    }

    [Fact]
    public async Task ReportsARenamedFileOnce() {
        var file = Path.Combine(root, "a.txt");
        var renamed = Path.Combine(root, "b.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch();

        File.Move(file, renamed);

        (await recorder.WaitForAsync(renamed, Token)).Should()
            .Equal(Renamed(file, renamed));
    }

    [Fact]
    public async Task ReportsADeletedFileOnce() {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch();

        File.Delete(file);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Deleted(file));
    }

    [Fact]
    public async Task ReportsChangesMadeTogetherInOneBatch() {
        var created = Path.Combine(root, "created.txt");
        var changed = Path.Combine(root, "changed.txt");
        var renamedFrom = Path.Combine(root, "before.txt");
        var renamedTo = Path.Combine(root, "after.txt");
        var deleted = Path.Combine(root, "deleted.txt");
        await File.WriteAllTextAsync(changed, "one", Token);
        await File.WriteAllTextAsync(renamedFrom, "one", Token);
        await File.WriteAllTextAsync(deleted, "one", Token);
        var (_, recorder) = Watch();

        await File.WriteAllTextAsync(created, "one", Token);
        await File.AppendAllTextAsync(changed, "two", Token);
        File.Move(renamedFrom, renamedTo);
        File.Delete(deleted);

        await WatchRecorder.WaitUntilAsync(() => recorder.Changes.Count >= 4, Token);
        await recorder.SettleAsync(Token);
        recorder.Batches.Should().ContainSingle();
        recorder.Batches[0].Should().BeEquivalentTo([
            Created(created),
            Changed(changed),
            Renamed(renamedFrom, renamedTo),
            Deleted(deleted),
        ]);
    }

    [Fact]
    public async Task ReportsAChangeInASubfolder() {
        var folder = Path.Combine(root, "sub", "deeper");
        Directory.CreateDirectory(folder);
        var (_, recorder) = Watch();
        var file = Path.Combine(folder, "a.txt");

        await File.WriteAllTextAsync(file, "one", Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Created(file));
    }

    [Fact]
    public async Task ReportsAChangeInAFolderMadeAfterTheWatchBegan() {
        var (_, recorder) = Watch();
        var folder = Path.Combine(root, "new");
        Directory.CreateDirectory(folder);
        await recorder.WaitForAsync(folder, Token);
        var file = Path.Combine(folder, "a.txt");

        await File.WriteAllTextAsync(file, "one", Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Created(file));
    }

    [Fact]
    public async Task ReportsARenamedFolderAsARename() {
        var folder = Path.Combine(root, "sub");
        var renamed = Path.Combine(root, "sub2");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "a.txt"), "one", Token);
        var (_, recorder) = Watch();

        Directory.Move(folder, renamed);

        (await recorder.WaitForAsync(renamed, Token)).Should()
            .Equal(Renamed(folder, renamed));
    }

    [Fact]
    public async Task ReportsASaveOverAFileAsAChangeToIt() {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch();

        await workspace.WriteFileAsync(file, "two"u8.ToArray(), Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Changed(file));
        recorder.Changes.Should().NotContain(
            change => change.Path != file,
            "the temporary file the save went through came and went within the batch"
        );
    }

    [Fact]
    public async Task ReportsASaveOfANewFileAsAChangeToIt() {
        var file = Path.Combine(root, "a.txt");
        var (_, recorder) = Watch();

        await workspace.WriteFileAsync(file, "one"u8.ToArray(), Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Changed(file));
        recorder.Changes.Should().NotContain(change => change.Path != file);
    }

    [Fact]
    public async Task RaisesBatchesOnTheThreadPool() {
        var (_, recorder) = Watch();
        var file = Path.Combine(root, "a.txt");

        await File.WriteAllTextAsync(file, "one", Token);
        await recorder.WaitForAsync(file, Token);

        recorder.AllOnThreadPool.Should().BeTrue();
    }

    [Fact]
    public async Task ReportsNothingOnceDisposed() {
        var (watch, recorder) = Watch();
        watch.Dispose();

        await File.WriteAllTextAsync(Path.Combine(root, "a.txt"), "one", Token);
        await recorder.SettleAsync(Token);

        recorder.Batches.Should().BeEmpty();
    }

    [Fact]
    public async Task StopsInTheMiddleOfABatchWhenDisposed() {
        var (watch, recorder) = Watch();

        await File.WriteAllTextAsync(Path.Combine(root, "a.txt"), "one", Token);
        watch.Dispose();
        await recorder.SettleAsync(Token);

        recorder.Batches.Should().BeEmpty("the batch hadn't closed when the watch was disposed");
    }

    [Fact]
    public async Task ReportsAWatcherErrorAsOneRescanOfTheFolder() {
        var (watch, recorder) = Watch();
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);

        ((LocalWorkspaceWatch)watch).OnError(null, new ErrorEventArgs(new InternalBufferOverflowException()));

        await WatchRecorder.WaitUntilAsync(() => recorder.Batches.Count > 0, Token);
        await recorder.SettleAsync(Token);
        recorder.Changes.Should().Equal(new WorkspaceChange(WorkspaceChangeKind.Rescan, root));
    }

    [Fact]
    public void WatchesTheFolderAsAFullPath() {
        var watch = workspace.Watch(root + Path.DirectorySeparatorChar);
        disposables.Add(watch);

        watch.Folder.Should().Be(root);
    }

    [Fact]
    public void DisposesTwiceWithoutComplaint() {
        var watch = workspace.Watch(root);

        watch.Dispose();

        FluentActions.Invoking(watch.Dispose).Should().NotThrow();
    }

    [Fact]
    public void RefusesAMissingFolder() {
        var missing = Path.Combine(root, "missing");

        FluentActions.Invoking(() => workspace.Watch(missing)).Should().Throw<WorkspaceException>()
            .Which.Should().Match<WorkspaceException>(e => e.Error == WorkspaceError.NotFound && e.Path == missing);
    }

    [Fact]
    public async Task RefusesAFile() {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);

        FluentActions.Invoking(() => workspace.Watch(file)).Should().Throw<WorkspaceException>()
            .Which.Error.Should().Be(WorkspaceError.Other);
    }

    private (IWorkspaceWatch Watch, WatchRecorder Recorder) Watch() {
        var watch = workspace.Watch(root);
        WatchRecorder recorder = new(watch);
        disposables.Add(watch);
        disposables.Add(recorder);
        return (watch, recorder);
    }
}
