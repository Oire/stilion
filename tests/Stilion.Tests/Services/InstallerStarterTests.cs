using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Oire.Stilion.Services;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// What <see cref="InstallerStarter"/> decides before and after it starts an installer, and what it holds meanwhile.
/// Starting one, no test does: a shell without a window stands for it, and the mutexes have names of the test's own.
/// </summary>
public sealed class InstallerStarterTests {
    private readonly string updatingMutex = "Stilion.Tests." + Guid.NewGuid().ToString("N");
    private readonly string installerMutex = "Stilion.Tests." + Guid.NewGuid().ToString("N");

    [Theory]
    [InlineData(true, "/ALLUSERS")]
    [InlineData(false, "/CURRENTUSER")]
    public void TheInstallerAsksNothingAndUpdatesTheSameInstallation(bool needsAdministrator, string scope) =>
        InstallerStarter.ArgumentsFor(needsAdministrator, null)
            .Should().Equal("/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", scope, "/UPDATE");

    [Fact]
    public void TheInstallerIsToldWhereItsLogGoes() =>
        InstallerStarter.ArgumentsFor(needsAdministrator: true, @"C:\Users\Ada L\logs\update-1.0.0.250.log")[^1]
            .Should().Be(@"/LOG=C:\Users\Ada L\logs\update-1.0.0.250.log");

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

    // The user refused Windows' question, or the file is no program.
    [Fact]
    public async Task WhenWindowsStartsNothingStilionHoldsNothing() {
        var isHeld = false;
        var starter = CreateStarter(_ => {
            isHeld = IsThere(updatingMutex);
            throw new Win32Exception(1223);
        });

        (await starter.StartAsync(@"C:\none\setup.exe", null)).Should().BeFalse();

        isHeld.Should().BeTrue("the installer looks for it as soon as it runs");
        IsThere(updatingMutex).Should().BeFalse();
    }

    [Fact]
    public async Task AnInstallerThatEndsBeforeItsReadyIsNoneAndStilionHoldsNothing() {
        var starter = CreateStarter(static _ => StartShell("exit 3"));

        (await starter.StartAsync(@"C:\none\setup.exe", null)).Should().BeFalse();

        IsThere(updatingMutex).Should().BeFalse();
    }

    [Fact]
    public async Task OnceTheInstallerIsReadyStilionHoldsWhatItWaitsFor() {
        ProcessStartInfo? asked = null;
        using Mutex installer = new(initiallyOwned: false, installerMutex);
        using var running = StartShell("pause");
        try {
            var starter = CreateStarter(start => {
                asked = start;
                return Process.GetProcessById(running.Id);
            });

            (await starter.StartAsync(@"C:\none\setup.exe", @"C:\none\update.log")).Should().BeTrue();

            asked!.FileName.Should().Be(@"C:\none\setup.exe");
            asked.UseShellExecute.Should().BeTrue("Windows asks for the rights it needs");
            asked.ArgumentList.Should().Contain("/UPDATE").And.Contain(@"/LOG=C:\none\update.log");
            running.HasExited.Should().BeFalse();
            AllowedOnUpdatingMutex().Should().BeEquivalentTo([
                (CurrentUser(), MutexRights.FullControl),
                // The installer may run as another account's administrator, and must see it all the same.
                (new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), MutexRights.Synchronize),
            ]);
        } finally {
            running.Kill(entireProcessTree: true);
        }
    }

    private InstallerStarter CreateStarter(Func<ProcessStartInfo, Process?> start) => new() {
        StartProcess = start,
        UpdatingMutex = updatingMutex,
        InstallerMutex = installerMutex,
    };

    /// <summary>Runs <paramref name="command"/> in a shell with no window, whose input is the test's.</summary>
    private static Process StartShell(string command) => Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c {command}") {
        CreateNoWindow = true,
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
    })!;

    private static bool IsThere(string mutex) {
        if (!Mutex.TryOpenExisting(mutex, out var opened)) {
            return false;
        }

        opened.Dispose();
        return true;
    }

    private static SecurityIdentifier CurrentUser() {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User!;
    }

    /// <summary>Who may do what with the mutex Stilion holds.</summary>
    private List<(SecurityIdentifier Who, MutexRights What)> AllowedOnUpdatingMutex() {
        using var mutex = Mutex.OpenExisting(updatingMutex);
        return [
            .. mutex.GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
                .Cast<MutexAccessRule>()
                .Select(static rule => ((SecurityIdentifier)rule.IdentityReference, rule.MutexRights)),
        ];
    }
}
