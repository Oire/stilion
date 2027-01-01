using AwesomeAssertions;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>
/// Writing a file another process holds for a moment, as an antivirus scanner, the search indexer
/// or a backup tool does: tried again on Windows for about a second, never on other errors, and
/// failing as <see cref="WorkspaceError.InUse"/>, with the step and the HRESULT named, when the file
/// stays held. Renaming waits as long, for a folder with an open file in it too. Reading and deleting a held file fail as in
/// use at once.
/// </summary>
public sealed class LocalWorkspaceHeldFileTests: IDisposable {
    private const string WindowsOnly = "Sharing violations, and trying again after one, are Windows'.";

    /// <summary>A folder of this test's own, so no other file is ever touched.</summary>
    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Engine.Tests",
        nameof(LocalWorkspaceHeldFileTests),
        Guid.NewGuid().ToString("N")
    );

    /// <summary>The waits the workspace asked for, in order.</summary>
    private readonly List<TimeSpan> waits = [];

    /// <summary>The handles the test holds files with, closed at the end if the test didn't.</summary>
    private readonly List<FileStream> holders = [];

    public LocalWorkspaceHeldFileTests() => Directory.CreateDirectory(root);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() {
        foreach (var holder in holders) {
            holder.Dispose();
        }

        FolderDeleter.Delete(root);
    }

    [Fact]
    public void WaitsAboutASecondInAllWithGrowingDelays() {
        var delays = LocalWorkspace.HeldFileRetryDelays;

        delays.Should().HaveCountGreaterThan(2);
        delays.Should().BeInAscendingOrder();
        delays[0].Should().BeLessThanOrEqualTo(TimeSpan.FromMilliseconds(50));
        TimeSpan.FromTicks(delays.Sum(delay => delay.Ticks)).Should().BeCloseTo(
            TimeSpan.FromSeconds(1),
            TimeSpan.FromMilliseconds(100)
        );
    }

    [Fact]
    public async Task SavesWhenTheFileIsHeldAgainstDeletingForAMoment() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        // Writing is shared, so the check that the file may be written passes; replacing it isn't.
        var holder = Hold(path, FileShare.ReadWrite);
        await using var workspace = Workspace(onWait: holder.Dispose);

        await workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await File.ReadAllTextAsync(path, Token)).Should().Be("new");
        waits.Should().ContainSingle("the file was let go during the first wait");
        Directory.GetFiles(root).Should().Equal([path], "the temporary file is renamed, not left behind");
    }

    [Fact]
    public async Task SavesWhenTheFileIsHeldAgainstWritingForAMoment() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        var holder = Hold(path, FileShare.Read);
        await using var workspace = Workspace(onWait: holder.Dispose);

        await workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await File.ReadAllTextAsync(path, Token)).Should().Be("new");
        waits.Should().ContainSingle();
        Directory.GetFiles(root).Should().Equal([path]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SavesWhenTheTemporaryFileIsHeldForAMoment(bool fileIsThere) {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = Path.Combine(root, "file.txt");
        if (fileIsThere) {
            WriteFile("file.txt", "old");
        }

        FileStream? holder = null;
        await using var workspace = Workspace(
            onWait: () => holder?.Dispose(),
            openTemporaryFile: temporary => {
                // As a scanner does: it opens the file just written, sharing all but deleting.
                FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                holder = Hold(temporary, FileShare.ReadWrite);
                return stream;
            }
        );

        await workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await File.ReadAllTextAsync(path, Token)).Should().Be("new");
        waits.Should().ContainSingle();
        Directory.GetFiles(root).Should().Equal([path]);
    }

    [Fact]
    public async Task WaitsForAHeldFileWithoutATestsDelays() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        var holder = Hold(path, FileShare.ReadWrite);
        await using LocalWorkspace workspace = new(root);
        await using Timer letGo = new(
            _ => holder.Dispose(),
            state: null,
            TimeSpan.FromMilliseconds(150),
            Timeout.InfiniteTimeSpan
        );

        await workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await File.ReadAllTextAsync(path, Token)).Should().Be("new");
        Directory.GetFiles(root).Should().Equal([path]);
    }

    [Fact]
    public async Task FailsNamingTheStepAndTheHResultWhenTheFileStaysHeld() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        var holder = Hold(path, FileShare.ReadWrite);
        await using var workspace = Workspace();

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        var thrown = (await write.Should().ThrowAsync<WorkspaceException>()).Which;
        thrown.Error.Should().Be(WorkspaceError.InUse, "another program holds it, and closing it there helps");
        thrown.Path.Should().Be(path);
        thrown.InnerException.Should().BeAssignableTo<IOException>();
        var times = LocalWorkspace.HeldFileRetryDelays.Count + 1;
        thrown.Message.Should().StartWith(
            $"Writing {path}: replacing it with the temporary file failed with HRESULT 0x"
        );
        thrown.Message.Should().Contain($"0x{thrown.InnerException!.HResult:X8}, tried {times} times over 1000 ms: ");
        waits.Should().Equal(LocalWorkspace.HeldFileRetryDelays);
        holder.Dispose();
        (await File.ReadAllTextAsync(path, Token)).Should().Be("old");
        Directory.GetFiles(root).Should().Equal([path], "the temporary file is removed");
    }

    [Fact]
    public async Task SharesOneSecondAmongTheSteps() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        // Against writing for the first two waits, then against deleting for good.
        var holder = Hold(path, FileShare.Read);
        await using var workspace = Workspace(onWait: () => {
            if (waits.Count == 2) {
                holder.Dispose();
                Hold(path, FileShare.ReadWrite);
            }
        });

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await write.Should().ThrowAsync<WorkspaceException>()).Which.Message.Should().Contain("replacing it");
        waits.Should().Equal(LocalWorkspace.HeldFileRetryDelays, "the check and the replace wait from one budget");
    }

    [Fact]
    public async Task StopsWaitingWhenCancelled() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        Hold(path, FileShare.ReadWrite);
        using CancellationTokenSource cancellation = new();
        await using LocalWorkspace workspace = new(
            root,
            recycleBin: null,
            LocalWorkspace.OpenTemporaryFile,
            (delay, token) => {
                waits.Add(delay);
                cancellation.Cancel();
                return Task.Delay(delay, token);
            }
        );

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), cancellation.Token);

        await write.Should().ThrowAsync<OperationCanceledException>();
        waits.Should().ContainSingle();
        Directory.GetFiles(root).Should().Equal([path], "the temporary file is removed");
    }

    [Fact]
    public async Task TriesNothingAgainWhenNothingHoldsTheFile() {
        var path = WriteFile("file.txt", "old");
        await using var workspace = Workspace();

        await workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);
        await workspace.WriteFileAsync(Path.Combine(root, "new.txt"), "new"u8.ToArray(), Token);

        waits.Should().BeEmpty();
    }

    [Fact]
    public async Task TriesNothingAgainForAReadOnlyFile() {
        var path = WriteFile("read-only.txt", "old");
        if (OperatingSystem.IsWindows()) {
            File.SetAttributes(path, FileAttributes.ReadOnly);
        } else {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }

        await using var workspace = Workspace();

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        var thrown = (await write.Should().ThrowAsync<WorkspaceException>()).Which;
        thrown.Error.Should().Be(WorkspaceError.AccessDenied);
        thrown.Message.Should().StartWith(
            $"Writing {path}: opening it to check it may be written failed with HRESULT 0x"
        );
        waits.Should().BeEmpty();
    }

    [Fact]
    public async Task TriesNothingAgainWhenTheTemporaryFileCantBeWritten() {
        var path = WriteFile("file.txt", "old");
        await using var workspace = Workspace(
            openTemporaryFile: temporary => new FailingStream(new FileStream(temporary, FileMode.CreateNew), 0)
        );

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        var thrown = (await write.Should().ThrowAsync<WorkspaceException>()).Which;
        thrown.Error.Should().Be(WorkspaceError.Other);
        thrown.Message.Should().StartWith($"Writing {path}: writing the temporary file failed with HRESULT 0x");
        thrown.Message.Should().EndWith(": There is not enough space on the disk.");
        waits.Should().BeEmpty();
        Directory.GetFiles(root).Should().Equal([path]);
    }

    [Fact]
    public async Task TriesNothingAgainWhenTheFolderIsntThere() {
        await using var workspace = Workspace();

        var write = () => workspace.WriteFileAsync(Path.Combine(root, "missing", "file.txt"), "new"u8.ToArray(), Token);

        (await write.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
        waits.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadingAFileHeldAgainstReadingSaysItIsInUse() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        Hold(path, FileShare.None);
        await using var workspace = Workspace();

        var read = () => workspace.ReadFileAsync(path, Token);

        var thrown = (await read.Should().ThrowAsync<WorkspaceException>()).Which;
        thrown.Error.Should().Be(WorkspaceError.InUse);
        thrown.Path.Should().Be(path);
    }

    [Fact]
    public async Task RenamingAFileHeldAgainstDeletingSaysItIsInUse() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        Hold(path, FileShare.ReadWrite);
        await using var workspace = Workspace();

        var rename = () => workspace.RenameAsync(path, Path.Combine(root, "renamed.txt"), Token);

        (await rename.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.InUse);
        File.Exists(path).Should().BeTrue();
        waits.Should().Equal(LocalWorkspace.HeldFileRetryDelays);
    }

    [Fact]
    public async Task RenamesAFileHeldForAMoment() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var holder = Hold(WriteFile("held.txt", "old"), FileShare.ReadWrite);
        await using var workspace = Workspace(onWait: holder.Dispose);

        await workspace.RenameAsync(Path.Combine(root, "held.txt"), Path.Combine(root, "renamed.txt"), Token);

        (await File.ReadAllTextAsync(Path.Combine(root, "renamed.txt"), Token)).Should().Be("old");
        waits.Should().ContainSingle();
    }

    // However the file is shared: Windows refuses to rename a folder while anything in it is open.
    [Theory]
    [InlineData(FileShare.Read)]
    [InlineData(FileShare.ReadWrite | FileShare.Delete)]
    public async Task RenamesAFolderWhoseFileIsHeldForAMoment(FileShare share) {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var folder = Directory.CreateDirectory(Path.Combine(root, "src")).FullName;
        var holder = Hold(WriteFile(Path.Combine("src", "main.cs"), "text"), share);
        await using var workspace = Workspace(onWait: holder.Dispose);

        await workspace.RenameAsync(folder, Path.Combine(root, "code"), Token);

        (await File.ReadAllTextAsync(Path.Combine(root, "code", "main.cs"), Token)).Should().Be("text");
        waits.Should().ContainSingle();
    }

    [Fact]
    public async Task AFolderWhoseFileStaysHeldKeepsItsName() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var folder = Directory.CreateDirectory(Path.Combine(root, "src")).FullName;
        Hold(WriteFile(Path.Combine("src", "main.cs"), "text"), FileShare.Read);
        await using var workspace = Workspace();

        var rename = () => workspace.RenameAsync(folder, Path.Combine(root, "code"), Token);

        await rename.Should().ThrowAsync<WorkspaceException>();
        waits.Should().Equal(LocalWorkspace.HeldFileRetryDelays);
        Directory.Exists(folder).Should().BeTrue();
    }

    [Fact]
    public async Task RenamingToATakenNameWaitsForNothing() {
        WriteFile("a.txt", "a");
        WriteFile("b.txt", "b");
        await using var workspace = Workspace();

        var rename = () => workspace.RenameAsync(Path.Combine(root, "a.txt"), Path.Combine(root, "b.txt"), Token);

        (await rename.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        waits.Should().BeEmpty();
    }

    [Fact]
    public async Task DeletingAFileHeldAgainstDeletingSaysItIsInUse() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = WriteFile("held.txt", "old");
        Hold(path, FileShare.ReadWrite);
        await using var workspace = Workspace();

        var delete = () => workspace.DeleteAsync(path, DeleteMode.Permanent, Token);

        (await delete.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.InUse);
        File.Exists(path).Should().BeTrue();
    }

    /// <summary>
    /// A workspace whose waits are recorded in <see cref="waits"/> and end at once, after
    /// <paramref name="onWait"/>; its temporary files are opened by <paramref name="openTemporaryFile"/>
    /// if given.
    /// </summary>
    private LocalWorkspace Workspace(Action? onWait = null, Func<string, Stream>? openTemporaryFile = null) =>
        new(
            root,
            recycleBin: null,
            openTemporaryFile ?? LocalWorkspace.OpenTemporaryFile,
            (delay, _) => {
                waits.Add(delay);
                onWait?.Invoke();
                return Task.CompletedTask;
            }
        );

    /// <summary>
    /// Opens <paramref name="path"/> to read, sharing only <paramref name="share"/>, as another
    /// process would.
    /// </summary>
    private FileStream Hold(string path, FileShare share) {
        FileStream holder = new(path, FileMode.Open, FileAccess.Read, share);
        holders.Add(holder);
        return holder;
    }

    private string WriteFile(string name, string content) {
        var path = Path.Combine(root, name);
        File.WriteAllText(path, content);
        return path;
    }
}
