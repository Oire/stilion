using AwesomeAssertions;
using Oire.Stilion.Utils;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// The <c>stilion</c> command with the app itself behind it (<see cref="BinCommandTests"/> have a stub): what it
/// prints, and that it lets go of the caller's output.
/// </summary>
public sealed class AppCommandTests: IDisposable {
    private const string VersionLine = $"{App.CommandName} {CommandLine.Version}";

    private readonly TestInstallation installation = TestInstallation.WithApp();

    public void Dispose() => installation.Dispose();

    [Fact]
    public async Task PrintsTheVersionToAPipe() {
        await ShouldBeTheVersion(await installation.RunInCmdAsync(VersionLine));
        await ShouldBeTheVersion(await installation.RunInPowerShellAsync("powershell.exe", $"$v = {VersionLine}; $v; exit $LASTEXITCODE"));
        await ShouldBeTheVersion(await installation.RunInGitBashAsync(VersionLine));
    }

    [Fact]
    public async Task PrintsTheVersionToAFile() {
        await ShouldBeTheVersion(await installation.RunInCmdAsync($"{VersionLine} > cmd.txt & type cmd.txt"));
        await ShouldBeTheVersion(
            await installation.RunInPowerShellAsync("powershell.exe", $"{VersionLine} > ps.txt; Get-Content ps.txt")
        );
        await ShouldBeTheVersion(await installation.RunInGitBashAsync($"{VersionLine} > bash.txt && cat bash.txt"));
    }

    [Theory]
    [InlineData($"cmd.exe /d /s /c \"{VersionLine}\"")]
    [InlineData($"powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{VersionLine}\"")]
    public async Task PrintsTheVersionToTheTerminal(string commandLine) =>
        (await installation.RunInTerminalAsync(commandLine)).Should().Contain(AppVersion.Current);

    [Fact]
    public async Task PrintsTheVersionToATerminalWithGitBash() {
        Assert.SkipUnless(File.Exists(TestInstallation.GitBash), "Git Bash isn't installed.");

        (await installation.RunInTerminalAsync($"\"{TestInstallation.GitBash}\" -c \"{VersionLine}\""))
            .Should().Contain(AppVersion.Current);
    }

    // What `$x = stilion .` waits for in PowerShell is the end of the output, which came only as Stilion exited.
    [Fact]
    public async Task ACallerThatReadsTheOutputToItsEndGoesOnWhileStilionRuns() {
        var name = $"{App.InstanceName}.Tests-{Guid.NewGuid():N}";
        using ManualResetEventSlim claimed = new();
        using ManualResetEventSlim release = new();
        // Stilion waits, with no window, until the copy that has the name takes its command line, which this
        // one's GUI thread does only once it's let go.
        var first = Gui.Run(() => {
            var instance = SingleInstance.Claim(name, []);
            claimed.Set();
            release.Wait(Gui.Timeout - TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            return instance;
        });
        try {
            claimed.Wait(TestContext.Current.CancellationToken);

            var run = await installation.RunInCmdAsync($"stilion {CommandLine.Instance} {name} a.cs");

            (await run.Output).Should().BeEmpty();
            (await run.Errors).Should().BeEmpty();
            var running = installation.FindRunning().Should().ContainSingle("the output ended before Stilion did").Subject;
            release.Set();
            await running.WaitForExitAsync(TestContext.Current.CancellationToken)
                .WaitAsync(TestInstallation.Timeout, TestContext.Current.CancellationToken);
        } finally {
            release.Set();
            var instance = await first;
            await Gui.Run(() => instance?.Dispose());
        }
    }

    private static async Task ShouldBeTheVersion(CommandRun run) {
        (await run.Output).Trim().Should().Be(AppVersion.Current);
        run.ExitCode.Should().Be(0);
    }
}
