using System.Runtime.Versioning;
using AwesomeAssertions;
using Oire.Stilion.Engine.Utils;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.Workspaces;

public sealed class LocalWorkspaceTests: IAsyncDisposable {
    /// <summary>A folder of this test's own, so no other file is ever touched.</summary>
    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Engine.Tests",
        nameof(LocalWorkspaceTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly LocalWorkspace workspace;

    public LocalWorkspaceTests() {
        Directory.CreateDirectory(root);
        workspace = new LocalWorkspace(root);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() {
        await workspace.DisposeAsync();
        if (!Directory.Exists(root)) {
            return;
        }

        // A read-only file would stop the delete on Windows.
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void IsLocalAndNamedAfterItsFolder() {
        workspace.Kind.Should().Be(WorkspaceKind.Local);
        workspace.Root.Should().Be(root);
        workspace.DisplayName.Should().Be(Path.GetFileName(root));
    }

    [Fact]
    public void TakesTheRootWithoutItsTrailingSeparator() =>
        new LocalWorkspace(root + Path.DirectorySeparatorChar).Root.Should().Be(root);

    [Fact]
    public void NamesARootOfTheFileSystemAfterItself() {
        var fileSystemRoot = Path.GetPathRoot(root)!;

        new LocalWorkspace(fileSystemRoot).DisplayName.Should().Be(fileSystemRoot);
    }

    [Fact]
    public void JoinsAndSplitsPaths() {
        var file = workspace.Combine(workspace.Combine(root, "src"), "main.cs");

        file.Should().Be(Path.Combine(root, "src", "main.cs"));
        workspace.GetName(file).Should().Be("main.cs");
        workspace.GetName(workspace.Combine(root, "src") + Path.DirectorySeparatorChar).Should().Be("src");
        workspace.GetParent(file).Should().Be(Path.Combine(root, "src"));
        workspace.GetParent(Path.GetPathRoot(root)!).Should().BeNull();
        workspace.GetRelativePath(file).Should().Be(Path.Combine("src", "main.cs"));
        workspace.GetRelativePath(root).Should().Be(".");
    }

    [Fact]
    public void TellsWhatIsUnderAFolder() {
        var source = Path.Combine(root, "src");

        workspace.IsUnder(Path.Combine(source, "main.cs"), source).Should().BeTrue();
        workspace.IsUnder(Path.Combine(source, "deep", "main.cs"), root).Should().BeTrue();
        workspace.IsUnder(source, source).Should().BeFalse("a folder isn't inside itself");
        workspace.IsUnder(source + "2", source).Should().BeFalse("a name that only begins the same isn't inside");
        workspace.IsUnder(root, source).Should().BeFalse();
        workspace.IsUnder(root, Path.GetPathRoot(root)!).Should().BeTrue();
    }

    [Fact]
    public void IgnoresLetterCaseUnderAFolderOnWindowsAlone() {
        var under = workspace.IsUnder(Path.Combine(root.ToUpperInvariant(), "A.TXT"), root.ToLowerInvariant());

        under.Should().Be(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS());
    }

    [Fact]
    public async Task WritesANewFileAndReadsItBack() {
        var path = Path.Combine(root, "new.txt");

        await workspace.WriteFileAsync(path, "hello\n"u8.ToArray(), Token);

        (await workspace.ReadFileAsync(path, Token)).Should().Equal("hello\n"u8.ToArray());
        Directory.GetFiles(root).Should().Equal([path], "the temporary file is renamed, not left behind");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1024 * 1024)]
    [InlineData((3 * 1024 * 1024) + 17)]
    public async Task TellsHowMuchOfAFileItHasRead(int length) {
        var path = Path.Combine(root, "large.bin");
        var content = new byte[length];
        new Random(length).NextBytes(content);
        await File.WriteAllBytesAsync(path, content, Token);
        ReadCounter progress = new();

        var read = await workspace.ReadFileAsync(path, Token, progress);

        read.AsSpan().SequenceEqual(content).Should().BeTrue();
        progress.Counts.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        progress.Counts.LastOrDefault().Should().Be(length);
        progress.Counts.Count.Should().BeGreaterThanOrEqualTo(length / (1024 * 1024), "it's told as the file is read, not at the end");
    }

    [Fact]
    public async Task StopsReadingWhenItsCanceled() {
        var path = Path.Combine(root, "large.bin");
        await File.WriteAllBytesAsync(path, new byte[4 * 1024 * 1024], Token);
        using CancellationTokenSource canceling = new();
        ReadCounter progress = new() { Counted = _ => canceling.Cancel() };

        var read = () => workspace.ReadFileAsync(path, canceling.Token, progress);

        await read.Should().ThrowAsync<OperationCanceledException>();
        progress.Counts.Should().ContainSingle();
    }

    [Fact]
    public async Task SaysWhyAFileCannotBeReadToldOfOrNot() {
        ReadCounter progress = new();

        var missing = () => workspace.ReadFileAsync(Path.Combine(root, "missing.txt"), Token, progress);
        var folder = () => workspace.ReadFileAsync(root, Token, progress);

        (await missing.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
        (await folder.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.Other);
        progress.Counts.Should().BeEmpty();
    }

    // Linux gives the files of /proc no size, though they hold text.
    [Fact]
    public async Task ReadsAFileLongerThanItsSizeSays() {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux has such files.");
        ReadCounter progress = new();

        var read = await workspace.ReadFileAsync("/proc/self/status", Token, progress);

        System.Text.Encoding.UTF8.GetString(read).Should().StartWith("Name:").And.EndWith("\n");
        progress.Counts[^1].Should().Be(read.Length);
    }

    [Fact]
    public async Task WritesOverAFileThatIsThere() {
        var path = Path.Combine(root, "old.txt");
        await File.WriteAllTextAsync(path, "a much longer old content", Token);

        await workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await File.ReadAllBytesAsync(path, Token)).Should().Equal("new"u8.ToArray());
        Directory.GetFiles(root).Should().Equal([path]);
    }

    [Fact]
    public async Task WritesAnEmptyFile() {
        var path = Path.Combine(root, "empty.txt");
        await File.WriteAllTextAsync(path, "content", Token);

        await workspace.WriteFileAsync(path, ReadOnlyMemory<byte>.Empty, Token);

        (await File.ReadAllBytesAsync(path, Token)).Should().BeEmpty();
    }

    [Fact]
    public async Task KeepsTheOldContentWholeWhenAWriteFailsPartway() {
        var path = Path.Combine(root, "precious.txt");
        await File.WriteAllTextAsync(path, "the old content", Token);
        await using LocalWorkspace failing = new(
            root,
            recycleBin: null,
            temporary => new FailingStream(new FileStream(temporary, FileMode.CreateNew), bytesBeforeFailing: 3)
        );

        var write = () => failing.WriteFileAsync(path, "the new content, longer than the old"u8.ToArray(), Token);

        var thrown = await write.Should().ThrowAsync<WorkspaceException>();
        thrown.Which.Error.Should().Be(WorkspaceError.Other);
        thrown.Which.Path.Should().Be(path);
        thrown.Which.InnerException.Should().BeOfType<IOException>();
        (await File.ReadAllTextAsync(path, Token)).Should().Be("the old content");
        Directory.GetFiles(root).Should().Equal([path], "the temporary file is removed");
    }

    [Fact]
    public async Task LeavesNoFileBehindWhenANewFilesWriteFails() {
        var path = Path.Combine(root, "new.txt");
        await using LocalWorkspace failing = new(
            root,
            recycleBin: null,
            temporary => new FailingStream(new FileStream(temporary, FileMode.CreateNew), bytesBeforeFailing: 0)
        );

        var write = () => failing.WriteFileAsync(path, "content"u8.ToArray(), Token);

        await write.Should().ThrowAsync<WorkspaceException>();
        Directory.GetFiles(root).Should().BeEmpty();
    }

    [Fact]
    public async Task LeavesTheFileAloneWhenAWriteIsCancelled() {
        var path = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(path, "old", Token);
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), cancellation.Token);

        await write.Should().ThrowAsync<OperationCanceledException>();
        (await File.ReadAllTextAsync(path, Token)).Should().Be("old");
        Directory.GetFiles(root).Should().Equal([path]);
    }

    [Fact]
    public async Task RefusesToWriteAReadOnlyFile() {
        var path = Path.Combine(root, "read-only.txt");
        await File.WriteAllTextAsync(path, "old", Token);
        MakeReadOnly(path);

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await write.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.AccessDenied);
        (await File.ReadAllTextAsync(path, Token)).Should().Be("old");
        Directory.GetFiles(root).Should().Equal([path]);
    }

    [Fact]
    public async Task RefusesToWriteIntoAFolderThatIsntThere() {
        var path = Path.Combine(root, "missing", "file.txt");

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await write.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
    }

    [Fact]
    public async Task RefusesToWriteOverAFolder() {
        var path = Path.Combine(root, "folder");
        Directory.CreateDirectory(path);

        var write = () => workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        (await write.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.Other);
    }

    [Fact]
    public async Task KeepsAFilesAttributesOnWindows() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "File attributes such as Hidden are Windows'.");
        var path = Path.Combine(root, "hidden.txt");
        await File.WriteAllTextAsync(path, "old", Token);
        File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.Archive);
        var created = File.GetCreationTimeUtc(path);

        await workspace.WriteFileAsync(path, "new"u8.ToArray(), Token);

        File.GetAttributes(path).Should().HaveFlag(FileAttributes.Hidden);
        File.GetCreationTimeUtc(path).Should().Be(created);
        (await File.ReadAllTextAsync(path, Token)).Should().Be("new");
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task WritesThroughASymlinkAndKeepsTheModeOnLinux() {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes, and links without Developer Mode, are Linux's.");
        var target = Path.Combine(root, "target.sh");
        var link = Path.Combine(root, "link.sh");
        await File.WriteAllTextAsync(target, "old", Token);
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        File.SetUnixFileMode(target, mode);
        File.CreateSymbolicLink(link, target);

        await workspace.WriteFileAsync(link, "new"u8.ToArray(), Token);

        new FileInfo(link).LinkTarget.Should().Be(target, "the link stays a link");
        (await File.ReadAllTextAsync(target, Token)).Should().Be("new");
        File.GetUnixFileMode(target).Should().Be(mode);
        Directory.GetFiles(root).Should().BeEquivalentTo([target, link]);
    }

    [Fact]
    public async Task ReportsAMissingFileAsNotFound() {
        var read = () => workspace.ReadFileAsync(Path.Combine(root, "missing.txt"), Token);

        var thrown = await read.Should().ThrowAsync<WorkspaceException>();
        thrown.Which.Error.Should().Be(WorkspaceError.NotFound);
        thrown.Which.Path.Should().Be(Path.Combine(root, "missing.txt"));
    }

    [Fact]
    public async Task ReportsAFolderReadAsAFileAsOther() {
        var read = () => workspace.ReadFileAsync(root, Token);

        (await read.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.Other);
    }

    [Fact]
    public async Task ListsNamesKindsAndSizes() {
        await File.WriteAllTextAsync(Path.Combine(root, "five.txt"), "12345", Token);
        await File.WriteAllTextAsync(Path.Combine(root, ".hidden"), "1", Token);
        Directory.CreateDirectory(Path.Combine(root, "src"));
        await File.WriteAllTextAsync(Path.Combine(root, "src", "nested.txt"), "not listed", Token);

        var entries = await workspace.ListAsync(root, Token);

        entries.Select(entry => (entry.Name, entry.Path, entry.Kind, entry.Size)).Should().BeEquivalentTo([
            ("five.txt", Path.Combine(root, "five.txt"), WorkspaceEntryKind.File, 5L),
            (".hidden", Path.Combine(root, ".hidden"), WorkspaceEntryKind.File, 1L),
            ("src", Path.Combine(root, "src"), WorkspaceEntryKind.Folder, 0L),
        ]);
        entries.Should().AllSatisfy(entry => entry.LastWriteTime.Offset.Should().Be(TimeSpan.Zero));
    }

    [Fact]
    public async Task LeavesOutTheTemporaryFileOfASaveBeingWritten() {
        IReadOnlyList<WorkspaceEntry> listed = [];
        await using LocalWorkspace writing = new(root, recycleBin: null, temporary => {
            var stream = LocalWorkspace.OpenTemporaryFile(temporary);
            File.WriteAllText(Path.Combine(root, "other.tmp"), "");
            listed = workspace.ListAsync(root, Token).GetAwaiter().GetResult();
            return stream;
        });

        await writing.WriteFileAsync(Path.Combine(root, "a.txt"), "one"u8.ToArray(), Token);

        listed.Select(entry => entry.Name).Should().Equal("other.tmp");
    }

    [Fact]
    public async Task ListsFilesWindowsHides() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Hidden and System are Windows' attributes.");
        var path = Path.Combine(root, "desktop.ini");
        await File.WriteAllTextAsync(path, "", Token);
        File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.System);

        var entries = await workspace.ListAsync(root, Token);

        entries.Select(entry => entry.Name).Should().Equal("desktop.ini");
    }

    [Fact]
    public async Task ListsLinksAsLinks() {
        LinkSupport.SkipUnlessAvailable(root);
        await File.WriteAllTextAsync(Path.Combine(root, "target.txt"), "123", Token);
        Directory.CreateDirectory(Path.Combine(root, "folder"));
        File.CreateSymbolicLink(Path.Combine(root, "file-link"), Path.Combine(root, "target.txt"));
        Directory.CreateSymbolicLink(Path.Combine(root, "folder-link"), Path.Combine(root, "folder"));
        File.CreateSymbolicLink(Path.Combine(root, "broken-link"), Path.Combine(root, "missing.txt"));

        var entries = await workspace.ListAsync(root, Token);

        entries.Select(entry => (entry.Name, entry.Kind, entry.Size)).Should().BeEquivalentTo([
            ("target.txt", WorkspaceEntryKind.File, 3L),
            ("folder", WorkspaceEntryKind.Folder, 0L),
            ("file-link", WorkspaceEntryKind.SymlinkToFile, 3L),
            ("folder-link", WorkspaceEntryKind.SymlinkToFolder, 0L),
            ("broken-link", WorkspaceEntryKind.SymlinkToFile, 0L),
        ]);
    }

    [Fact]
    public async Task ReportsListingAMissingFolderAsNotFound() {
        var list = () => workspace.ListAsync(Path.Combine(root, "missing"), Token);

        (await list.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
    }

    [Fact]
    public async Task ReportsListingAFileAsOther() {
        var path = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(path, "", Token);

        var list = () => workspace.ListAsync(path, Token);

        (await list.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.Other);
    }

    [Fact]
    public async Task DescribesAFileAFolderAndNothing() {
        var path = Path.Combine(root, "four.txt");
        await File.WriteAllTextAsync(path, "1234", Token);

        var file = await workspace.GetInfoAsync(path, Token);
        var folder = await workspace.GetInfoAsync(root, Token);
        var missing = await workspace.GetInfoAsync(Path.Combine(root, "missing.txt"), Token);

        file.Should().BeEquivalentTo(new {
            Path = path,
            Kind = WorkspaceEntryKind.File,
            Size = 4L,
            LastWriteTime = new DateTimeOffset(File.GetLastWriteTimeUtc(path)),
        });
        folder!.Kind.Should().Be(WorkspaceEntryKind.Folder);
        missing.Should().BeNull();
    }

    // A share this computer doesn't have, as while its server restarts, or a folder that denies access: a file open from
    // there isn't deleted.
    [Fact]
    public async Task NeverTakesWhatCantBeLookedAtForNothing() {
        if (OperatingSystem.IsWindows()) {
            await ShouldNotBeMissing(@"\\127.0.0.1\stilion-no-such-share\folder");
            return;
        }

        var barred = Path.Combine(root, "barred");
        var folder = Path.Combine(barred, "folder");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "file.txt"), "text", Token);
        using (new UnreadableFolder(barred)) {
            await ShouldNotBeMissing(folder);
        }
    }

    private async Task ShouldNotBeMissing(string folder) {
        var file = Path.Combine(folder, "file.txt");
        PathPresence.MayBeThere(file).Should().BeTrue();
        Func<Task>[] operations = [
            () => workspace.GetInfoAsync(file, Token),
            () => workspace.GetInfoAsync(folder, Token),
            () => workspace.ListAsync(folder, Token),
            () => workspace.RenameAsync(file, Path.Combine(folder, "new.txt"), Token),
            () => workspace.CreateFileAsync(Path.Combine(folder, "new.txt"), Token),
            () => workspace.WriteFileAsync(file, "new"u8.ToArray(), Token),
        ];
        foreach (var operation in operations) {
            (await operation.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().NotBe(WorkspaceError.NotFound);
        }
    }

    [Fact]
    public void OnlyWhatIsntThereIsMissing() {
        var file = Path.Combine(root, "file.txt");
        File.WriteAllText(file, "");

        PathPresence.MayBeThere(file).Should().BeTrue();
        PathPresence.MayBeThere(root).Should().BeTrue();
        PathPresence.MayBeThere(Path.Combine(root, "missing.txt")).Should().BeFalse();
        PathPresence.MayBeThere(Path.Combine(root, "missing", "missing.txt")).Should().BeFalse();
        PathPresence.MayBeThere(Path.Combine(file, "under a file.txt")).Should().BeFalse();
    }

    [Fact]
    public async Task CreatesAFileAndAFolder() {
        var file = Path.Combine(root, "new.txt");
        var folder = Path.Combine(root, "new folder");

        await workspace.CreateFileAsync(file, Token);
        await workspace.CreateDirectoryAsync(folder, Token);

        File.Exists(file).Should().BeTrue();
        new FileInfo(file).Length.Should().Be(0);
        Directory.Exists(folder).Should().BeTrue();
    }

    [Fact]
    public async Task RefusesToCreateWhatIsThere() {
        var file = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(file, "keep me", Token);
        var folder = Path.Combine(root, "folder");
        Directory.CreateDirectory(folder);

        var createFile = () => workspace.CreateFileAsync(file, Token);
        var createFileOverFolder = () => workspace.CreateFileAsync(folder, Token);
        var createFolder = () => workspace.CreateDirectoryAsync(folder, Token);
        var createFolderOverFile = () => workspace.CreateDirectoryAsync(file, Token);

        (await createFile.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        (await createFileOverFolder.Should().ThrowAsync<WorkspaceException>())
            .Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        (await createFolder.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        (await createFolderOverFile.Should().ThrowAsync<WorkspaceException>())
            .Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        (await File.ReadAllTextAsync(file, Token)).Should().Be("keep me");
    }

    [Fact]
    public async Task RefusesToCreateInAFolderThatIsntThere() {
        var createFile = () => workspace.CreateFileAsync(Path.Combine(root, "missing", "new.txt"), Token);
        var createFolder = () => workspace.CreateDirectoryAsync(Path.Combine(root, "missing", "new"), Token);

        (await createFile.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
        (await createFolder.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
        Directory.Exists(Path.Combine(root, "missing")).Should().BeFalse();
    }

    [Fact]
    public async Task RenamesAFileAndAFolder() {
        var file = Path.Combine(root, "old.txt");
        await File.WriteAllTextAsync(file, "content", Token);
        var folder = Path.Combine(root, "old");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "inside.txt"), "inside", Token);

        await workspace.RenameAsync(file, Path.Combine(root, "new.txt"), Token);
        await workspace.RenameAsync(folder, Path.Combine(root, "new"), Token);

        File.Exists(file).Should().BeFalse();
        (await File.ReadAllTextAsync(Path.Combine(root, "new.txt"), Token)).Should().Be("content");
        Directory.Exists(folder).Should().BeFalse();
        (await File.ReadAllTextAsync(Path.Combine(root, "new", "inside.txt"), Token)).Should().Be("inside");
    }

    [Fact]
    public async Task RenamesToAnotherLetterCase() {
        var file = Path.Combine(root, "readme.md");
        await File.WriteAllTextAsync(file, "content", Token);
        var folder = Path.Combine(root, "docs");
        Directory.CreateDirectory(folder);

        await workspace.RenameAsync(file, Path.Combine(root, "README.md"), Token);
        await workspace.RenameAsync(folder, Path.Combine(root, "Docs"), Token);

        Directory.GetFileSystemEntries(root).Select(Path.GetFileName).Should().BeEquivalentTo(["README.md", "Docs"]);
    }

    [Fact]
    public async Task RefusesToRenameOverWhatIsThere() {
        var file = Path.Combine(root, "a.txt");
        var other = Path.Combine(root, "b.txt");
        await File.WriteAllTextAsync(file, "a", Token);
        await File.WriteAllTextAsync(other, "b", Token);
        var folder = Path.Combine(root, "folder");
        Directory.CreateDirectory(folder);

        var renameOverFile = () => workspace.RenameAsync(file, other, Token);
        var renameOverFolder = () => workspace.RenameAsync(file, folder, Token);
        var renameFolderOverFile = () => workspace.RenameAsync(folder, other, Token);

        (await renameOverFile.Should().ThrowAsync<WorkspaceException>())
            .Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        (await renameOverFolder.Should().ThrowAsync<WorkspaceException>())
            .Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        (await renameFolderOverFile.Should().ThrowAsync<WorkspaceException>())
            .Which.Error.Should().Be(WorkspaceError.AlreadyExists);
        (await File.ReadAllTextAsync(other, Token)).Should().Be("b");
    }

    [Fact]
    public async Task ReportsRenamingWhatIsntThereAsNotFound() {
        var rename = () => workspace.RenameAsync(Path.Combine(root, "missing"), Path.Combine(root, "new"), Token);

        (await rename.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
    }

    [Fact]
    public async Task RenamesALinkAndNotItsTarget() {
        LinkSupport.SkipUnlessAvailable(root);
        var folder = Path.Combine(root, "folder");
        Directory.CreateDirectory(folder);
        Directory.CreateSymbolicLink(Path.Combine(root, "folder-link"), folder);
        var file = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(file, "", Token);
        File.CreateSymbolicLink(Path.Combine(root, "file-link"), file);

        await workspace.RenameAsync(Path.Combine(root, "folder-link"), Path.Combine(root, "renamed-folder"), Token);
        await workspace.RenameAsync(Path.Combine(root, "file-link"), Path.Combine(root, "renamed-file"), Token);

        new DirectoryInfo(Path.Combine(root, "renamed-folder")).LinkTarget.Should().Be(folder);
        new FileInfo(Path.Combine(root, "renamed-file")).LinkTarget.Should().Be(file);
        Directory.GetFileSystemEntries(root).Select(Path.GetFileName).Should().BeEquivalentTo([
            "folder", "file.txt", "renamed-folder", "renamed-file",
        ]);
    }

    [Fact]
    public async Task DeletesAFileAndAFolderForGood() {
        var file = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(file, "", Token);
        var folder = Path.Combine(root, "folder");
        Directory.CreateDirectory(Path.Combine(folder, "nested"));
        await File.WriteAllTextAsync(Path.Combine(folder, "nested", "inside.txt"), "", Token);

        await workspace.DeleteAsync(file, DeleteMode.Permanent, Token);
        await workspace.DeleteAsync(folder, DeleteMode.Permanent, Token);

        Directory.GetFileSystemEntries(root).Should().BeEmpty();
    }

    [Fact]
    public async Task DeletesALinkAndNotItsTarget() {
        LinkSupport.SkipUnlessAvailable(root);
        var target = Path.Combine(root, "folder");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "inside.txt"), "keep me", Token);
        var link = Path.Combine(root, "link");
        Directory.CreateSymbolicLink(link, target);

        await workspace.DeleteAsync(link, DeleteMode.Permanent, Token);

        Directory.Exists(link).Should().BeFalse();
        (await File.ReadAllTextAsync(Path.Combine(target, "inside.txt"), Token)).Should().Be("keep me");
    }

    [Fact]
    public async Task ReportsDeletingWhatIsntThereAsNotFound() {
        var missing = Path.Combine(root, "missing.txt");
        RecordingRecycleBin bin = new();
        await using LocalWorkspace withBin = new(root, bin);

        var deletePermanently = () => workspace.DeleteAsync(missing, DeleteMode.Permanent, Token);
        var recycle = () => withBin.DeleteAsync(missing, DeleteMode.RecycleBin, Token);

        (await deletePermanently.Should().ThrowAsync<WorkspaceException>())
            .Which.Error.Should().Be(WorkspaceError.NotFound);
        (await recycle.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
        bin.Recycled.Should().BeEmpty();
    }

    [Fact]
    public async Task SendsToTheRecycleBinItWasGiven() {
        var file = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(file, "", Token);
        RecordingRecycleBin bin = new();
        await using LocalWorkspace withBin = new(root, bin);

        await withBin.DeleteAsync(file, DeleteMode.RecycleBin, Token);

        bin.Recycled.Should().Equal(file);
    }

    [Fact]
    public async Task RefusesTheRecycleBinWithoutOne() {
        var file = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(file, "keep me", Token);

        var recycle = () => workspace.DeleteAsync(file, DeleteMode.RecycleBin, Token);

        (await recycle.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.Other);
        File.Exists(file).Should().BeTrue("it is never deleted for good instead");
    }

    [Fact]
    public async Task StopsBeforeStartingWhenCancelled() {
        var file = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(file, "", Token);
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        var delete = () => workspace.DeleteAsync(file, DeleteMode.Permanent, cancellation.Token);
        var list = () => workspace.ListAsync(root, cancellation.Token);

        await delete.Should().ThrowAsync<OperationCanceledException>();
        await list.Should().ThrowAsync<OperationCanceledException>();
        File.Exists(file).Should().BeTrue();
    }

    private static void MakeReadOnly(string path) {
        if (OperatingSystem.IsWindows()) {
            File.SetAttributes(path, FileAttributes.ReadOnly);
        } else {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }
}
