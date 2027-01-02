using AwesomeAssertions;
using Microsoft.Win32;
using Oire.Stilion.Engine.Search;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion.Tests;

/// <summary>
/// The smoke run shows a window, so it runs on the GUI thread, as it does inside
/// <c>Application.Run</c> in the app.
/// </summary>
public sealed class SmokeTests: IDisposable {
    /// <summary>A folder of this test's own, so the real smoke failure file in %TEMP% is never touched.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "SmokeTests",
        Guid.NewGuid().ToString("N")
    );

    public SmokeTests() => Directory.CreateDirectory(folder);

    private string FailureFile => Path.Combine(folder, CommandLine.SmokeFailureFileName);

    public void Dispose() => FolderDeleter.Delete(folder);

    private Task<int> Run(IReadOnlyList<SmokeExpectation> expectations) =>
        Gui.Run(() => Smoke.RunAsync(expectations, FailureFile));

    [Fact]
    public async Task PassesWithTheBuiltInExpectations() {
        var exitCode = await Run(Smoke.BuiltInExpectations);

        exitCode.Should().Be(ExitCode.Success, File.Exists(FailureFile) ? File.ReadAllText(FailureFile) : "");
        File.Exists(FailureFile).Should().BeFalse();
    }

    // The main window, with its menus, colors the sample as the theme says.
    [Fact]
    public async Task TheWindowCheckPasses() {
        var failure = await Gui.Run(Smoke.CheckWindow);

        failure.Should().BeNull();
    }

    [Fact]
    public void ChecksTheLineInsideTheBlockComment() {
        // The line after the one that opens the comment is a comment only if the tokenizer state
        // carried over, so the built-in checks must include it.
        Smoke.BuiltInExpectations.Should().Contain(expectation =>
            expectation.Line == 4 && expectation.Scope.StartsWith("comment.block", StringComparison.Ordinal)
        );
        Smoke.Lines[2].Should().Contain("/*").And.NotContain("*/");
    }

    [Fact]
    public async Task DeletesAFailureFileLeftByAnEarlierRun() {
        File.WriteAllText(FailureFile, "An earlier failure.");

        var exitCode = await Run(Smoke.BuiltInExpectations);

        exitCode.Should().Be(ExitCode.Success);
        File.Exists(FailureFile).Should().BeFalse();
    }

    [Fact]
    public async Task FailsAndNamesTheLineAndScopeOfAWrongExpectation() {
        SmokeExpectation wrong = new(4, "and goes on", "string.quoted.double.cs");

        var exitCode = await Run([.. Smoke.BuiltInExpectations, wrong]);

        exitCode.Should().Be(ExitCode.Error);
        var failure = File.ReadAllText(FailureFile);
        failure.Should().Contain("Line 4").And.Contain("string.quoted.double.cs").And.Contain("comment.block.cs");
        // Only the wrong expectation failed.
        failure.Trim().Split('\n').Should().ContainSingle();
    }

    [Fact]
    public async Task FailsOnALineTheSampleDoesNotHave() {
        var exitCode = await Run([new(Smoke.Lines.Count + 1, "using", "keyword")]);

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain($"Line {Smoke.Lines.Count + 1}").And.Contain("no such line");
    }

    [Fact]
    public async Task FailsOnTextTheLineDoesNotContain() {
        var exitCode = await Run([new(1, "namespace", "keyword")]);

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain("Line 1").And.Contain("doesn't contain");
    }

    // The published build proves the grammars embedded in stilion.exe load; here, the check itself.
    [Fact]
    public void CarriedGrammarCheckPassesWithKotlinsKeyword() {
        Smoke.KotlinLine.Should().StartWith("fun ");

        Smoke.CheckCarriedGrammars().Should().BeNull();
    }

    // The published build proves imported grammars, JSON and property list, load from their files.
    [Fact]
    public void UpdateCheckPasses() => Smoke.CheckUpdates().Should().BeNull();

    // The published build proves the shell's COM object there, on users' computers too.
    [Fact]
    public void AssociationCheckPassesAndLeavesNothing() {
        Smoke.CheckAssociations().Should().BeNull();

        foreach (var path in new[] { @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts", @"Software\Classes" }) {
            using var key = Registry.CurrentUser.OpenSubKey(path)!;
            key.GetSubKeyNames().Should().NotContain(static name => name.StartsWith(Smoke.SmokeExtension, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task ToolCheckPassesWithNoRipgrepBesideTheProgram() =>
        (await Smoke.CheckToolsAsync(new RipgrepLocator(null, folder, static _ => null), folder)).Should().BeNull();

    // As the installer puts it there: Test-Installer.ps1 counts on this check.
    [Fact]
    public async Task ToolCheckFindsTheRipgrepBesideTheProgramAndSearchesWithIt() {
        var installed = Path.Combine(folder, "rg.exe");
        File.Copy(TestRipgrep.Path, installed);

        (await Smoke.CheckToolsAsync(new RipgrepLocator(null, folder, static _ => null), folder)).Should().BeNull();

        var failure = await Smoke.CheckToolsAsync(
            new RipgrepLocator(null, folder, static name => name == RipgrepLocator.PathVariable ? Environment.ProcessPath : null),
            folder
        );
        failure.Should().Contain("not at " + installed, "a search would use another one");
    }

    [Fact]
    public void ImportedLanguageCheckPasses() => Smoke.CheckImportedLanguages().Should().BeNull();

    [Fact]
    public Task WindowCheckPassesAndClosesItsWindow() => Gui.Run(async () => {
        // Windows other tests destroyed go when wxWidgets next goes idle.
        await Gui.WaitUntil(() => Window.FindWindowByLabel(App.Name) is null);

        Smoke.CheckWindow().Should().BeNull();

        await Gui.WaitUntil(() => Window.FindWindowByLabel(App.Name) is null);
        Gui.TakeUnhandled().Should().BeEmpty();
    });

    // The published build proves the session's serializer and backups work, kept and restored.
    [Fact]
    public Task SessionCheckPassesAndClosesItsWindows() => Gui.Run(async () => {
        Smoke.CheckSession().Should().BeNull();

        await Gui.WaitUntil(() => Window.FindWindowByLabel(App.Name) is null);
        Gui.TakeUnhandled().Should().BeEmpty();
    });

    // A wrong expectation fails the tokenizer checks, and the window check still runs, and what
    // it reports goes beside theirs.
    [Fact]
    public async Task WindowCheckRunsAfterAFailedTokenizerCheckAndReports() {
        var windowChecks = 0;
        string? CheckWindow() {
            windowChecks++;
            return "Window, line 9: a window failure.";
        }

        var exitCode = await Gui.Run(() => Smoke.RunAsync([new(1, "namespace", "keyword")], FailureFile, CheckWindow));

        exitCode.Should().Be(ExitCode.Error);
        windowChecks.Should().Be(1);
        File.ReadAllText(FailureFile).Should().Contain("Line 1").And.Contain("Window, line 9: a window failure.");
    }

    [Fact]
    public async Task FailsWhenOnlyTheWindowCheckFails() {
        static string? CheckWindow() => throw new InvalidOperationException("TOM broke.");

        var exitCode = await Gui.Run(() => Smoke.RunAsync(Smoke.BuiltInExpectations, FailureFile, CheckWindow));

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain("The window check threw an exception").And.Contain("TOM broke.");
    }

    [Fact]
    public async Task StartsPrismWithoutSpeaking() {
        // The announcer check asks for prism's No Speech backend, which a real screen reader never hears.
        var failure = await Gui.Run(Smoke.CheckAnnouncer);

        failure.Should().BeNull();
    }

    [Fact]
    public void ReadsAWindows1251File() {
        var failure = Smoke.CheckTextFiles();

        failure.Should().BeNull();
    }
}
