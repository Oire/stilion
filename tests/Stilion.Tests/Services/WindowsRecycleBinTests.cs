using System.Buffers.Binary;
using System.Security.Principal;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Shell;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// The Recycle Bin, for real: each test moves only a file it created itself, in a folder of its
/// own, and takes that one item back out of the bin afterwards. It finds the item by the original
/// path the bin keeps for it, which holds two GUIDs of the test's own, and touches nothing else in
/// the bin; when it can't find its item for certain, it leaves the bin alone and says so in a
/// warning.
/// </summary>
public sealed class WindowsRecycleBinTests: IDisposable {
    /// <summary>The <c>$I</c> file of Windows 10 and later: the original path's length, then the path.</summary>
    private const long IndexVersionWithLength = 2;

    /// <summary>The <c>$I</c> file of Windows Vista to 8.1: the original path in a fixed <c>MAX_PATH</c> buffer.</summary>
    private const long IndexVersionFixed = 1;

    /// <summary>Where the original path starts in a <c>$I</c> file of version 1, after version, size and time.</summary>
    private const int FixedPathOffset = 24;

    /// <summary>Where the original path's length is in a <c>$I</c> file of version 2.</summary>
    private const int PathLengthOffset = 24;

    /// <summary>Where the original path starts in a <c>$I</c> file of version 2.</summary>
    private const int LengthPrefixedPathOffset = 28;

    private readonly string folderName = Guid.NewGuid().ToString("N");
    private readonly string folder;

    public WindowsRecycleBinTests() {
        folder = Path.Combine(Path.GetTempPath(), "Stilion.Tests", folderName);
        Directory.CreateDirectory(folder);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task MovesAFileToTheRecycleBin() {
        var fileName = Guid.NewGuid().ToString("N") + ".txt";
        var path = Path.Combine(folder, fileName);
        await File.WriteAllTextAsync(path, "Stilion's Recycle Bin test; safe to delete.", Token);

        await new WindowsRecycleBin().RecycleAsync(path, Token);

        File.Exists(path).Should().BeFalse();
        Directory.GetFileSystemEntries(folder).Should().BeEmpty();
        TakeOutOfTheRecycleBin(path, fileName);
    }

    [Fact]
    public async Task MovesAFolderWithItsFilesToTheRecycleBin() {
        var subfolderName = Guid.NewGuid().ToString("N");
        var path = Path.Combine(folder, subfolderName);
        Directory.CreateDirectory(path);
        await File.WriteAllTextAsync(Path.Combine(path, "inside.txt"), "safe to delete", Token);

        await new WindowsRecycleBin().RecycleAsync(path, Token);

        Directory.Exists(path).Should().BeFalse();
        TakeOutOfTheRecycleBin(path, subfolderName);
    }

    [Fact]
    public async Task ReportsAMissingFileAsNotFound() {
        var path = Path.Combine(folder, "missing.txt");

        var recycle = () => new WindowsRecycleBin().RecycleAsync(path, Token);

        var thrown = await recycle.Should().ThrowAsync<WorkspaceException>();
        thrown.Which.Error.Should().Be(WorkspaceError.NotFound);
        thrown.Which.Path.Should().Be(path);
    }

    [Fact]
    public async Task ReportsAFileAnotherProgramHoldsAsInUse() {
        var fileName = Guid.NewGuid().ToString("N") + ".txt";
        var path = Path.Combine(folder, fileName);
        await File.WriteAllTextAsync(path, "Stilion's Recycle Bin test; safe to delete.", Token);
        var recycle = () => new WindowsRecycleBin().RecycleAsync(path, Token);

        try {
            // As another program does: open, sharing all but deleting.
            await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                var thrown = await recycle.Should().ThrowAsync<WorkspaceException>();
                thrown.Which.Error.Should().Be(WorkspaceError.InUse);
            }

            File.Exists(path).Should().BeTrue("a file in use stays where it is");
        } finally {
            if (!File.Exists(path)) {
                TakeOutOfTheRecycleBin(path, fileName);
            }
        }
    }

    [Fact]
    public async Task DoesNothingWhenCancelledBeforehand() {
        var path = Path.Combine(folder, "kept.txt");
        await File.WriteAllTextAsync(path, "", Token);
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        var recycle = () => new WindowsRecycleBin().RecycleAsync(path, cancellation.Token);

        await recycle.Should().ThrowAsync<OperationCanceledException>();
        File.Exists(path).Should().BeTrue();
    }

    [Fact]
    public async Task GoesThroughALocalWorkspace() {
        var fileName = Guid.NewGuid().ToString("N") + ".txt";
        var path = Path.Combine(folder, fileName);
        await File.WriteAllTextAsync(path, "safe to delete", Token);
        await using LocalWorkspace workspace = new(folder, new WindowsRecycleBin());

        await workspace.DeleteAsync(path, DeleteMode.RecycleBin, Token);

        File.Exists(path).Should().BeFalse();
        TakeOutOfTheRecycleBin(path, fileName);
    }

    [Fact]
    public void LetsADeleteToTheBinGoOn() {
        PermanentDeleteBlocker blocker = new();

        blocker.PreDeleteItem(FileOperation.DeleteRecycleIfPossible, 0).Should().Be(HResult.Ok);
        blocker.StoppedPermanentDelete.Should().BeFalse();
    }

    [Fact]
    public void StopsADeleteForGood() {
        PermanentDeleteBlocker blocker = new();

        blocker.PreDeleteItem(0, 0).Should().Be(HResult.Abort);
        blocker.StoppedPermanentDelete.Should().BeTrue();
    }

    [Fact]
    public void KeepsWhatTheShellSaidOfTheDelete() {
        PermanentDeleteBlocker blocker = new();

        blocker.PostDeleteItem(FileOperation.DeleteRecycleIfPossible, 0, HResult.Ok, newlyCreated: 1);

        blocker.WasDeleteReported.Should().BeTrue();
        blocker.DeleteResult.Should().Be(HResult.Ok);
        blocker.WasRecycled.Should().BeTrue();
    }

    /// <summary>
    /// Deletes for good the one item in the Recycle Bin whose original path ends in this test's
    /// folder and <paramref name="name"/>, both GUIDs: its <c>$I</c> file, which holds the original
    /// path, and its <c>$R</c> file or folder, the item itself. Anything less certain leaves the bin
    /// alone, with a warning.
    /// </summary>
    private void TakeOutOfTheRecycleBin(string path, string name) {
        var user = WindowsIdentity.GetCurrent().User?.Value;
        var bin = user is null ? null : Path.Combine(Path.GetPathRoot(path)!, "$Recycle.Bin", user);
        if (bin is null || !Directory.Exists(bin)) {
            Warn($"The Recycle Bin folder wasn't found; {path} was left in the bin.");
            return;
        }

        var ending = Path.DirectorySeparatorChar + folderName + Path.DirectorySeparatorChar + name;
        EnumerationOptions everything = new() { AttributesToSkip = FileAttributes.None };
        var indexes = Directory.EnumerateFiles(bin, "$I*", everything)
            .Where(index => ReadOriginalPath(index)?.EndsWith(ending, StringComparison.OrdinalIgnoreCase) == true)
            .ToList();
        if (indexes.Count != 1) {
            Warn($"{indexes.Count} items in the Recycle Bin matched {path}; the bin was left alone.");
            return;
        }

        var index = indexes[0];
        var item = Path.Combine(bin, "$R" + Path.GetFileName(index)[2..]);
        if (Directory.Exists(item)) {
            Directory.Delete(item, recursive: true);
        } else if (File.Exists(item)) {
            File.Delete(item);
        }

        File.Delete(index);
    }

    /// <summary>The original path a <c>$I</c> file keeps, or null when it isn't a format this knows.</summary>
    private static string? ReadOriginalPath(string index) {
        byte[] bytes;
        try {
            bytes = File.ReadAllBytes(index);
        } catch (IOException) {
            return null;
        } catch (UnauthorizedAccessException) {
            return null;
        }

        if (bytes.Length < LengthPrefixedPathOffset) {
            return null;
        }

        var version = BinaryPrimitives.ReadInt64LittleEndian(bytes);
        string text;
        if (version == IndexVersionWithLength) {
            var characters = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PathLengthOffset));
            if (characters <= 0 || LengthPrefixedPathOffset + (characters * 2) > bytes.Length) {
                return null;
            }

            text = Encoding.Unicode.GetString(bytes, LengthPrefixedPathOffset, characters * 2);
        } else if (version == IndexVersionFixed) {
            text = Encoding.Unicode.GetString(bytes, FixedPathOffset, bytes.Length - FixedPathOffset);
        } else {
            return null;
        }

        var end = text.IndexOf('\0', StringComparison.Ordinal);
        return end >= 0 ? text[..end] : text;
    }

    private static void Warn(string message) => TestContext.Current.AddWarning(message);
}
