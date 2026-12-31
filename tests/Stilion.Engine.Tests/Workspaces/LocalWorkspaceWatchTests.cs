using AwesomeAssertions;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>
/// The watch on the real file system, on Windows and Linux, whose watchers report the same
/// operations differently (<see cref="WorkspaceChangeBatchTests"/> feeds each way as it comes).
/// </summary>
public sealed class LocalWorkspaceWatchTests: IAsyncDisposable {
    /// <summary>A folder of this test's own, so no other file is ever touched.</summary>
    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Engine.Tests",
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsACreatedFileOnce(bool includeSubfolders) {
        var (_, recorder) = Watch(includeSubfolders);
        var file = Path.Combine(root, "a.txt");

        await File.WriteAllTextAsync(file, "one", Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Created(file));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsAChangedFileOnce(bool includeSubfolders) {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch(includeSubfolders);

        await File.AppendAllTextAsync(file, "two", Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Changed(file));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsARenamedFileOnce(bool includeSubfolders) {
        var file = Path.Combine(root, "a.txt");
        var renamed = Path.Combine(root, "b.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch(includeSubfolders);

        File.Move(file, renamed);

        (await recorder.WaitForAsync(renamed, Token)).Should()
            .Equal(Renamed(file, renamed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsADeletedFileOnce(bool includeSubfolders) {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch(includeSubfolders);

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
    public async Task WithoutSubfoldersReportsNoChangeInASubfolder() {
        var folder = Path.Combine(root, "sub");
        Directory.CreateDirectory(folder);
        var (_, recorder) = Watch(includeSubfolders: false);
        var inside = Path.Combine(folder, "a.txt");
        var file = Path.Combine(root, "b.txt");

        await File.WriteAllTextAsync(inside, "one", Token);
        await File.AppendAllTextAsync(inside, "two", Token);
        // After them: a watch reports in order, so what it heard of them has come once this has.
        await File.WriteAllTextAsync(file, "one", Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Created(file));
        recorder.Changes.Should().NotContain(
            change => change.Path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || (change.OldPath ?? "").StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal),
            "nothing inside a subfolder is watched"
        );
    }

    [Fact]
    public async Task WithoutSubfoldersReportsAFileMovedInFromASubfolderAsCreated() {
        var folder = Path.Combine(root, "sub");
        Directory.CreateDirectory(folder);
        var inside = Path.Combine(folder, "a.txt");
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(inside, "one", Token);
        var (_, recorder) = Watch(includeSubfolders: false);

        File.Move(inside, file);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Created(file));
        recorder.Changes.Should().NotContain(change => change.Path == inside || change.OldPath == inside);
    }

    [Fact]
    public async Task WithoutSubfoldersReportsAFileMovedOutToASubfolderAsDeleted() {
        var folder = Path.Combine(root, "sub");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(root, "a.txt");
        var inside = Path.Combine(folder, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch(includeSubfolders: false);

        File.Move(file, inside);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Deleted(file));
        recorder.Changes.Should().NotContain(change => change.Path == inside || change.OldPath == inside);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaysWhetherItIncludesSubfolders(bool includeSubfolders) {
        var (watch, _) = Watch(includeSubfolders);

        watch.IncludesSubfolders.Should().Be(includeSubfolders);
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsARenamedFolderAsARename(bool includeSubfolders) {
        var folder = Path.Combine(root, "sub");
        var renamed = Path.Combine(root, "sub2");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "a.txt"), "one", Token);
        var (_, recorder) = Watch(includeSubfolders);

        Directory.Move(folder, renamed);

        // Windows may also report the folder changed, under its new name, when it gets round to the
        // folder's last write time, which the file written in it moved: that says nothing against
        // the rename. A rename told as the folder deleted and another created would.
        var changes = await recorder.WaitForAsync(renamed, Token);
        changes.Should().ContainSingle(change => change.Kind == WorkspaceChangeKind.Renamed)
            .Which.Should().Be(Renamed(folder, renamed));
        changes.Should().OnlyContain(
            change => change.Kind == WorkspaceChangeKind.Renamed
                || (change.Kind == WorkspaceChangeKind.Changed && change.Path == renamed)
        );
        recorder.Changes.Should().NotContain(change => change.Path == folder, "the folder was renamed, not deleted");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsASaveOverAFileAsAChangeToIt(bool includeSubfolders) {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);
        var (_, recorder) = Watch(includeSubfolders);

        await workspace.WriteFileAsync(file, "two"u8.ToArray(), Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Changed(file));
        recorder.Changes.Should().NotContain(
            change => change.Path != file,
            "the temporary file the save went through came and went within the batch"
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsASaveOfANewFileAsAChangeToIt(bool includeSubfolders) {
        var file = Path.Combine(root, "a.txt");
        var (_, recorder) = Watch(includeSubfolders);

        await workspace.WriteFileAsync(file, "one"u8.ToArray(), Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Changed(file));
        recorder.Changes.Should().NotContain(change => change.Path != file);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ReportsASaveThatSpansTwoBatchesAsAChangeToItsFile(bool includeSubfolders, bool fileIsThere) {
        var file = Path.Combine(root, "a.txt");
        var other = Path.Combine(root, "b.txt");
        if (fileIsThere) {
            await File.WriteAllTextAsync(file, "one", Token);
        }

        var (_, recorder) = Watch(includeSubfolders);
        await using LocalWorkspace slow = new(root, recycleBin: null, temporary => {
            var stream = LocalWorkspace.OpenTemporaryFile(temporary);
            // The watch reports in order: once it has told of a file made later, the batch that heard the
            // temporary file created has closed, however long the disk takes.
            File.WriteAllText(other, "one");
            SpinWait.SpinUntil(() => recorder.Changes.Contains(Created(other)), WatchRecorder.Timeout)
                .Should().BeTrue("the watch tells of the other file");
            return stream;
        });

        await slow.WriteFileAsync(file, "two"u8.ToArray(), Token);

        (await recorder.WaitForAsync(file, Token)).Should().Equal(Changed(file));
        recorder.Changes.Should().OnlyContain(change => change.Path == file || change.Path == other);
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

        var rescan = new WorkspaceChange(WorkspaceChangeKind.Rescan, root);
        await WatchRecorder.WaitUntilAsync(() => recorder.Changes.Contains(rescan), Token);
        await recorder.SettleAsync(Token);
        // The batch the error lands in is the rescan alone (WorkspaceChangeBatchTests prove it takes
        // the place of everything else the batch heard). On a slow machine the file's events can
        // close a batch of their own before the error, or come after the rescan's batch has closed.
        recorder.Batches.Should().ContainSingle(batch => batch.Contains(rescan))
            .Which.Should().Equal(rescan);
        recorder.Changes.Should().OnlyContain(change => change == rescan || change.Path == file);
    }

    [Fact]
    public void WatchesTheFolderAsAFullPath() {
        var watch = workspace.Watch(root + Path.DirectorySeparatorChar, includeSubfolders: true);
        disposables.Add(watch);

        watch.Folder.Should().Be(root);
    }

    [Fact]
    public void DisposesTwiceWithoutComplaint() {
        var watch = workspace.Watch(root, includeSubfolders: true);

        watch.Dispose();

        FluentActions.Invoking(watch.Dispose).Should().NotThrow();
    }

    [Fact]
    public void RefusesAMissingFolder() {
        var missing = Path.Combine(root, "missing");

        FluentActions.Invoking(() => workspace.Watch(missing, includeSubfolders: false)).Should().Throw<WorkspaceException>()
            .Which.Should().Match<WorkspaceException>(e => e.Error == WorkspaceError.NotFound && e.Path == missing);
    }

    [Fact]
    public async Task RefusesAFile() {
        var file = Path.Combine(root, "a.txt");
        await File.WriteAllTextAsync(file, "one", Token);

        FluentActions.Invoking(() => workspace.Watch(file, includeSubfolders: false)).Should().Throw<WorkspaceException>()
            .Which.Error.Should().Be(WorkspaceError.Other);
    }

    private (IWorkspaceWatch Watch, WatchRecorder Recorder) Watch(bool includeSubfolders = true) {
        var watch = workspace.Watch(root, includeSubfolders);
        WatchRecorder recorder = new(watch);
        disposables.Add(watch);
        disposables.Add(recorder);
        return (watch, recorder);
    }
}
