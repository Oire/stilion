using AwesomeAssertions;
using Oire.Stilion.Services;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// What <see cref="InstallerStarter"/> decides before and after it starts an installer. Starting one, no test does.
/// </summary>
public sealed class InstallerStarterTests {
    [Theory]
    [InlineData(true, "/ALLUSERS")]
    [InlineData(false, "/CURRENTUSER")]
    public void TheInstallerAsksNothingAndUpdatesTheSameInstallation(bool needsAdministrator, string scope) =>
        InstallerStarter.ArgumentsFor(needsAdministrator)
            .Should().Equal("/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", scope, "/UPDATE");

    [Theory]
    [InlineData(@"C:\Users\Ada\Programs\Oire\Stilion\", true)]
    [InlineData(@"c:\users\ada\programs\oire\stilion", true)]
    [InlineData(@"C:\Users\Ada\Programs\Oire", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ItsForTheUserAloneOnlyWhereItWasInstalledSo(string? userFolder, bool expected) =>
        InstallerStarter.IsInstalledForUser(@"C:\Users\Ada\Programs\Oire\Stilion\", userFolder).Should().Be(expected);

    [Fact]
    public async Task AnInstallerIsReadyOnceItSaysSo() {
        var asked = 0;

        var isReady = await InstallerStarter.WaitUntilReadyAsync(() => ++asked == 3, static () => false, TimeSpan.FromSeconds(10));

        isReady.Should().BeTrue();
        asked.Should().Be(3);
    }

    // As when the user refuses Windows' question: the installer ends without a word.
    [Fact]
    public async Task AnInstallerThatEndedIsntReadyWhateverItSaid() =>
        (await InstallerStarter.WaitUntilReadyAsync(static () => true, static () => true, TimeSpan.FromSeconds(10))).Should().BeFalse();

    [Fact]
    public async Task AnInstallerThatNeverAnswersIsGivenUp() =>
        (await InstallerStarter.WaitUntilReadyAsync(static () => false, static () => false, TimeSpan.FromMilliseconds(50))).Should().BeFalse();
}
