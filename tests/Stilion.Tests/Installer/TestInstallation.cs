using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// Stilion as the installer lays it out, in a folder of the test's own, with <see cref="StubProgram"/> or the
/// app itself (<see cref="WithApp"/>) for <c>stilion.exe</c>, and the repository's <c>bin</c> commands. Shells run with <c>bin</c> first on their
/// <c>PATH</c>, in <see cref="WorkFolder"/>, with no window, for <see cref="Timeout"/> at most.
/// </summary>
internal sealed class TestInstallation: IDisposable {
    /// <summary>How long a shell, or the program it starts, may take: Windows PowerShell is slow to start on CI.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(TestInstallation),
        Guid.NewGuid().ToString("N")
    );

    public TestInstallation() : this(StubProgram.CopyTo) { }

    /// <param name="placeProgram">Puts the program at the path it's given.</param>
    private TestInstallation(Action<string> placeProgram) {
        // What a user can name a folder that cmd.exe reads as its own signs.
        AppFolder = Path.Combine(root, "Program Files (x86)", "R & D ^1 50% !", App.Name);
        WorkFolder = Path.Combine(root, "my work");
        Directory.CreateDirectory(Bin);
        Directory.CreateDirectory(WorkFolder);
        placeProgram(Executable);
        foreach (var name in new[] { "stilion.cmd", "stilion" }) {
            File.Copy(RepositoryFolder.Combine("installer", "bin", name), Path.Combine(Bin, name));
        }
    }

    /// <summary>An installation of the app the tests were built with, which has files beside it, unlike a published one.</summary>
    public static TestInstallation WithApp() => new(static executable => {
        foreach (var pattern in new[] { $"{App.CommandName}.exe", "*.dll", $"{App.CommandName}.*.json" }) {
            foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, pattern)) {
                File.Copy(file, Path.Combine(Path.GetDirectoryName(executable)!, Path.GetFileName(file)));
            }
        }
    });

    public string AppFolder { get; }

    /// <summary>The folder the commands are typed in.</summary>
    public string WorkFolder { get; }

    public string Executable => Path.Combine(AppFolder, $"{App.CommandName}.exe");

    private string Bin => Path.Combine(AppFolder, "bin");

    /// <summary>Git for Windows' own bash: never the one on <c>PATH</c>, which may be WSL's.</summary>
    public static string GitBash { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        @"Git\bin\bash.exe"
    );

    /// <summary>The <c>PATH</c> shells run with.</summary>
    private string SearchPath => $"{Bin};{Environment.GetEnvironmentVariable("PATH")}";

    private string Hold => Path.Combine(AppFolder, StubProgram.HoldName);

    private string Record => Path.Combine(AppFolder, StubProgram.RecordName);

    /// <summary>Keeps the program running once started, as Stilion runs on, until <see cref="Release"/>.</summary>
    public void HoldProgram() => File.WriteAllText(Hold, "");

    public void Release() => File.Delete(Hold);

    /// <summary>The processes of this installation's program that run now.</summary>
    public IReadOnlyList<Process> FindRunning() => [
        .. Process.GetProcessesByName(App.CommandName).Where(process => {
            try {
                return String.Equals(process.MainModule?.FileName, Executable, StringComparison.OrdinalIgnoreCase);
            } catch (Exception error) when (error is Win32Exception or InvalidOperationException) {
                // Another user's, or one that has just ended.
                return false;
            }
        }),
    ];

    /// <summary>Whether the program recorded in <paramref name="start"/> still runs.</summary>
    public static bool IsRunning(StubStart start) {
        try {
            using var process = Process.GetProcessById(start.ProcessId);
            return !process.HasExited;
        } catch (ArgumentException) {
            return false;
        }
    }

    /// <summary>Runs <paramref name="line"/> in cmd.exe, as typed at its prompt.</summary>
    /// <param name="line">The command line.</param>
    /// <param name="options">More options for cmd.exe.</param>
    public Task<CommandRun> RunInCmdAsync(string line, string options = "") =>
        RunAsync(new ProcessStartInfo("cmd.exe", $"/d {options} /s /c \"{line}\""));

    /// <summary>Runs <paramref name="line"/> in a PowerShell, as typed at its prompt.</summary>
    public Task<CommandRun> RunInPowerShellAsync(string program, string line) => RunAsync(
        new ProcessStartInfo(program) {
            ArgumentList = {
                "-NoProfile",
                "-NonInteractive",
                "-ExecutionPolicy",
                "Bypass",
                "-EncodedCommand",
                Convert.ToBase64String(Encoding.Unicode.GetBytes(line)),
            },
        }
    );

    /// <summary>Runs <paramref name="line"/> in Git Bash, as typed at its prompt; skips the test where there's none.</summary>
    public Task<CommandRun> RunInGitBashAsync(string line) {
        Assert.SkipUnless(File.Exists(GitBash), "Git Bash isn't installed.");
        return RunAsync(new ProcessStartInfo(GitBash) { ArgumentList = { "-c", line } });
    }

    /// <summary>
    /// What the terminal shows as <paramref name="commandLine"/>, a shell and what it runs, goes to its end in
    /// one, with nothing redirected (<see cref="PseudoConsole"/>).
    /// </summary>
    public Task<string> RunInTerminalAsync(string commandLine) =>
        PseudoConsole.RunAsync(commandLine, WorkFolder, SearchPath, Timeout);

    /// <summary>What the program recorded, once it has started and its record can be read whole.</summary>
    public async Task<StubStart> WaitForStartAsync() {
        var token = TestContext.Current.CancellationToken;
        var watch = Stopwatch.StartNew();
        while (true) {
            try {
                var lines = await File.ReadAllLinesAsync(Record, token);
                return new StubStart(Int32.Parse(lines[0], provider: null), lines[1], lines[2..]);
            } catch (IOException error) {
                // It isn't there yet, or the program still holds it: renaming it, as it does, opens it too.
                if (watch.Elapsed > Timeout) {
                    throw new TimeoutException("The command didn't start the program, or its record can't be read.", error);
                }
            }

            await Task.Delay(20, token);
        }
    }

    /// <summary>Forgets the program's last start, once it has exited, so the next can be recorded.</summary>
    public async Task ForgetStartAsync() {
        await WaitForStartAsync();
        File.Delete(Record);
    }

    public void Dispose() {
        Release();
        for (var attempt = 0; ; attempt++) {
            try {
                Directory.Delete(root, recursive: true);
                return;
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < 50) {
                // The program is still on its way out.
                Thread.Sleep(100);
            }
        }
    }

    private async Task<CommandRun> RunAsync(ProcessStartInfo start) {
        start.WorkingDirectory = WorkFolder;
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.Environment["PATH"] = SearchPath;
        var token = TestContext.Current.CancellationToken;
        using var shell = Process.Start(start)!;
        shell.StandardInput.Close();
        // Read to the end only by who awaits them: a program the shell left running may hold them open.
        var output = shell.StandardOutput.ReadToEndAsync(token).WaitAsync(Timeout, token);
        var errors = shell.StandardError.ReadToEndAsync(token).WaitAsync(Timeout, token);
        try {
            await shell.WaitForExitAsync(token).WaitAsync(Timeout, token);
        } catch {
            shell.Kill(entireProcessTree: true);
            throw;
        }

        return new CommandRun(shell.ExitCode, output, errors);
    }
}
