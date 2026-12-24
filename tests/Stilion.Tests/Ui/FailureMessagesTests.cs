using AwesomeAssertions;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Ui;

/// <summary>Why a file of the app's own couldn't be read or written, in Stilion's words, never .NET's.</summary>
public sealed class FailureMessagesTests {
    public static TheoryData<Exception, string> Failures() => new() {
        { new UnauthorizedAccessException("net"), "You don't have permission." },
        { new FileNotFoundException("net"), "The file or folder isn't there anymore." },
        { new DirectoryNotFoundException("net"), "The file or folder isn't there anymore." },
        { new IOException("net", HResult.SharingViolation), "Another program has the file open. Close it there and try again." },
        { new IOException("net", HResult.LockViolation), "Another program has the file open. Close it there and try again." },
        { new IOException("net"), "The log has the details." },
    };

    [Theory]
    [MemberData(nameof(Failures), DisableDiscoveryEnumeration = true)]
    public void SaysWhyInItsOwnWords(Exception error, string reason) => FailureMessages.Reason(error).Should().Be(reason);

    [Fact]
    public void SaysThatSearchNeedsRipgrep() =>
        FailureMessages.RipgrepMissing.Should().Be("Search needs ripgrep, which wasn't found.");

    [Theory]
    [InlineData((int)WorkspaceError.NotFound, "The folder C:\\a isn't there anymore.")]
    [InlineData((int)WorkspaceError.AccessDenied, "You don't have permission to search C:\\a.")]
    [InlineData((int)WorkspaceError.Other, "Stilion couldn't search C:\\a. The log has the details.")]
    public void SaysWhyTheFolderWasntSearched(int error, string message) =>
        FailureMessages.Search(@"C:\a", (WorkspaceError)error).Should().Be(message);

    [Theory]
    [InlineData((int)ToolDownloadError.Connection, "Stilion couldn't download ripgrep, because the connection to the server failed.")]
    [InlineData((int)ToolDownloadError.WrongFile, "The file downloaded for ripgrep isn't the right one, so Stilion deleted it.")]
    [InlineData((int)ToolDownloadError.Disk, "Stilion couldn't save ripgrep on the disk.")]
    [InlineData((int)ToolDownloadError.Other, "Stilion couldn't download ripgrep. The log has the details.")]
    public void SaysWhyRipgrepWasntDownloaded(int error, string message) =>
        FailureMessages.DownloadRipgrep((ToolDownloadError)error).Should().Be(message);
}
