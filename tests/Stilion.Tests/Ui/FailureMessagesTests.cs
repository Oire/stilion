using AwesomeAssertions;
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
}
