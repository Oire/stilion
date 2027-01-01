using AwesomeAssertions;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// The <c>stilion</c> command the installer puts on <c>PATH</c> (<c>installer/bin</c>), typed in cmd.exe,
/// both PowerShells and Git Bash: what reaches <c>stilion.exe</c>, and that the shell goes on at once.
/// </summary>
public sealed class BinCommandTests: IDisposable {
    private readonly TestInstallation installation = new();

    public void Dispose() => installation.Dispose();

    /// <summary>Checks that the command ended with success and started the program there with <paramref name="arguments"/>.</summary>
    private async Task ShouldHaveStarted(CommandRun run, params string[] arguments) {
        var start = await installation.WaitForStartAsync();
        start.Arguments.Should().Equal(arguments);
        start.CurrentFolder.Should().Be(installation.WorkFolder);
        (await run.Errors).Should().BeEmpty();
        (await run.Output).Should().BeEmpty();
        run.ExitCode.Should().Be(0);
    }

    // The program may still hold its record as the test finds it.
    [Fact]
    public async Task TheRecordIsReadOnceTheProgramHasLetItGo() {
        var record = Path.Combine(installation.AppFolder, StubProgram.RecordName);
        Task<StubStart> waiting;
        using (StreamWriter writer = new(new FileStream(record, FileMode.CreateNew, FileAccess.Write, FileShare.Read))) {
            await writer.WriteLineAsync("42");
            await writer.FlushAsync(TestContext.Current.CancellationToken);
            waiting = installation.WaitForStartAsync();
            await Task.Delay(100, TestContext.Current.CancellationToken);
            waiting.Exception.Should().BeNull();
            waiting.IsCompleted.Should().BeFalse();
            await writer.WriteLineAsync(@"C:\work");
            await writer.WriteLineAsync("a.cs");
        }

        var start = await waiting;
        start.ProcessId.Should().Be(42);
        start.CurrentFolder.Should().Be(@"C:\work");
        start.Arguments.Should().Equal("a.cs");
    }

    [Theory]
    [InlineData("")]
    [InlineData("file.cs:12", "file.cs:12")]
    [InlineData("\"a b.cs:3:4\" ..\\c.cs", "a b.cs:3:4", "..\\c.cs")]
    [InlineData("\"R & D.cs\" \"c&d.cs\" x\"e & f\".cs", "R & D.cs", "c&d.cs", "xe & f.cs")]
    [InlineData("\"a^b.cs\"", "a^b.cs")]
    [InlineData("100%.txt \"50% off.txt\"", "100%.txt", "50% off.txt")]
    [InlineData("hey!.txt \"!OS!.txt\"", "hey!.txt", "!OS!.txt")]
    [InlineData("(x).cs \"y (1).cs\" a,b;c=d.txt", "(x).cs", "y (1).cs", "a,b;c=d.txt")]
    [InlineData("Привет.txt \"שלום (2).txt\" 日本.cs", "Привет.txt", "שלום (2).txt", "日本.cs")]
    [InlineData("\"\" z.cs", "", "z.cs")]
    // A quote left open, which cmd.exe allows.
    [InlineData("\"a b.cs", "a b.cs")]
    public async Task CmdPassesTheArgumentsAsTyped(string typed, params string[] expected) =>
        await ShouldHaveStarted(await installation.RunInCmdAsync($"stilion {typed}"), expected);

    [Fact]
    public async Task CmdPassesExclamationMarksWithDelayedExpansionOn() => await ShouldHaveStarted(
        await installation.RunInCmdAsync("stilion \"hey!.txt\"", "/v:on"),
        "hey!.txt"
    );

    // %~dp0 is the current folder in a batch file started so, unless it's read in a subroutine.
    [Fact]
    public async Task CmdFindsStilionWhenTheCommandIsInQuotes() =>
        await ShouldHaveStarted(await installation.RunInCmdAsync("\"stilion\" a.cs"), "a.cs");

    [Fact]
    public async Task AFolderInQuotesWithABackslashAtItsEndOpensThatFolder() {
        var run = await installation.RunInCmdAsync("stilion \"C:\\my folder\\\"");

        run.ExitCode.Should().Be(0);
        var start = await installation.WaitForStartAsync();
        StartupOptions.Parse([.. start.Arguments]).Paths.Should().Equal(@"C:\my folder\");
    }

    [Fact]
    public async Task ABatchFileGoesOnAfterItWhileStilionRuns() {
        var batch = Path.Combine(installation.WorkFolder, "go.cmd");
        var after = Path.Combine(installation.WorkFolder, "after.txt");
        // The error level the batch file had before isn't taken for the command's.
        await File.WriteAllTextAsync(
            batch,
            "@echo off\r\ncmd /c exit 3\r\ncall stilion \"a b.cs\"\r\n> after.txt echo after %ERRORLEVEL%\r\n",
            TestContext.Current.CancellationToken
        );
        installation.HoldProgram();

        await installation.RunInCmdAsync($"\"{batch}\"");

        var start = await installation.WaitForStartAsync();
        TestInstallation.IsRunning(start).Should().BeTrue("nothing waited for it");
        start.Arguments.Should().Equal("a b.cs");
        (await File.ReadAllTextAsync(after, TestContext.Current.CancellationToken)).Trim().Should().Be("after 0");
    }

    [Theory]
    [InlineData("powershell.exe")]
    [InlineData("pwsh.exe")]
    public async Task PowerShellPassesTheArgumentsAsTyped(string program) => await ShouldHaveStarted(
        await RunInPowerShellAsync(
            program,
            "stilion file.cs:12 'R & D (1).cs:3' 'a b^c.cs' 50%.txt 'hey!.txt' 'Привет.txt'"
        ),
        "file.cs:12",
        "R & D (1).cs:3",
        "a b^c.cs",
        "50%.txt",
        "hey!.txt",
        "Привет.txt"
    );

    // PowerShell puts no quotes around a name without spaces, and cmd.exe would take its & for the next command.
    [Theory]
    [InlineData("powershell.exe")]
    [InlineData("pwsh.exe")]
    public async Task PowerShellPassesAnAmpersandInQuotesOfItsOwn(string program) =>
        await ShouldHaveStarted(await RunInPowerShellAsync(program, "stilion '\"a&b.cs\"'"), "a&b.cs");

    [Theory]
    [InlineData("")]
    [InlineData("file.cs:12 dir/f.cs ../x.cs:3:4", "file.cs:12", "dir/f.cs", "../x.cs:3:4")]
    [InlineData(
        "/c/repo/x.cs /c/repo/x.cs:12 /c/repo/x.cs:12:3",
        @"C:\repo\x.cs", @"C:\repo\x.cs:12", @"C:\repo\x.cs:12:3"
    )]
    [InlineData("'/c/my repo/' /c/ next.cs", @"C:\my repo\", @"C:\", "next.cs")]
    [InlineData(
        @"'C:\my repo\' 'C:\repo\x.cs:12:3' C:/repo/x.cs:12",
        @"C:\my repo\", @"C:\repo\x.cs:12:3", "C:/repo/x.cs:12"
    )]
    [InlineData("//server/share/x.cs '//server/my share/x.cs:3'", "//server/share/x.cs", "//server/my share/x.cs:3")]
    [InlineData(
        "'R & D.cs' 'c&d.cs' 'a^b.cs' '%OS%.txt' 'hey!.txt' '(x).cs'",
        "R & D.cs", "c&d.cs", "a^b.cs", "%OS%.txt", "hey!.txt", "(x).cs"
    )]
    [InlineData("Привет.txt '/c/папка/שלום (2).cs:5'", "Привет.txt", @"C:\папка\שלום (2).cs:5")]
    [InlineData("'' z.cs 'p;q.cs'", "", "z.cs", "p;q.cs")]
    public async Task GitBashPassesTheArgumentsWithWindowsPaths(string typed, params string[] expected) =>
        await ShouldHaveStarted(await installation.RunInGitBashAsync($"stilion {typed}"), expected);

    [Fact]
    public async Task GitBashGoesOnWhileStilionRunsAndLetsGoOfTheOutput() {
        installation.HoldProgram();

        var run = await installation.RunInGitBashAsync("echo \"got $(stilion a.cs)\"");

        (await run.Output).Trim().Should().Be("got");
        TestInstallation.IsRunning(await installation.WaitForStartAsync()).Should().BeTrue("nothing waited for it");
    }

    [Fact]
    public async Task EveryShellWaitsForTheVersionAndPrintsIt() {
        var line = $"stilion {CommandLine.OptionPrefix}version";

        await ShouldPrintTheVersion(await installation.RunInCmdAsync(line));
        await ShouldPrintTheVersion(await installation.RunInCmdAsync($"{line} > v.txt & type v.txt"), exitCode: 0);
        await ShouldPrintTheVersion(await RunInPowerShellAsync("powershell.exe", $"$v = {line}; $v; exit $LASTEXITCODE"));
        await ShouldPrintTheVersion(await installation.RunInGitBashAsync(line));

        async Task ShouldPrintTheVersion(CommandRun run, int exitCode = StubProgram.VersionExitCode) {
            (await run.Output).Trim().Should().Be(StubProgram.Version);
            run.ExitCode.Should().Be(exitCode);
            await installation.ForgetStartAsync();
        }
    }

    [Fact]
    public async Task SaysThatStilionIsMissing() {
        File.Delete(installation.Executable);

        await ShouldSayMissing(await installation.RunInCmdAsync("stilion a.cs"));
        await ShouldSayMissing(await installation.RunInGitBashAsync("stilion a.cs"));

        static async Task ShouldSayMissing(CommandRun run) {
            (await run.Errors).Should().StartWith("stilion: ").And.Contain("is missing");
            run.ExitCode.Should().Be(1);
        }
    }

    [Fact]
    public void TheBatchFileHasWindowsLineEndingsAndTheShellScriptUnixOnes() {
        var batch = File.ReadAllText(RepositoryFolder.Combine("installer", "bin", "stilion.cmd"));
        var script = File.ReadAllText(RepositoryFolder.Combine("installer", "bin", "stilion"));

        batch.Replace("\r\n", "").Should().NotContainAny("\r", "\n");
        script.Should().NotContain("\r").And.StartWith("#!/bin/sh\n");
    }

    /// <summary>Runs <paramref name="line"/> in <paramref name="program"/>; skips the test where it isn't installed.</summary>
    private Task<CommandRun> RunInPowerShellAsync(string program, string line) {
        var isInstalled = Environment.GetEnvironmentVariable("PATH")!
            .Split(Path.PathSeparator)
            .Any(folder => File.Exists(Path.Combine(folder, program)));
        Assert.SkipUnless(isInstalled, $"{program} isn't installed.");
        return installation.RunInPowerShellAsync(program, line);
    }
}
