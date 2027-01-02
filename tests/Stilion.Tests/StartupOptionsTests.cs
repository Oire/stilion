using AwesomeAssertions;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion.Tests;

/// <summary>
/// The command line: its options, and what each path asks to open (<see cref="StartupOptions.ResolvePath"/>),
/// against files and folders in the test's own folder.
/// </summary>
public sealed class StartupOptionsTests: IDisposable {
    /// <summary>The test's own folder, the current folder its relative paths resolve against.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(StartupOptionsTests),
        Guid.NewGuid().ToString("N")
    );

    public StartupOptionsTests() => Directory.CreateDirectory(folder);

    public void Dispose() => FolderDeleter.Delete(folder);

    /// <summary>Writes an empty file <paramref name="name"/> in the test's folder; returns its full path.</summary>
    private string WriteFile(string name) {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    private OpenRequest Resolve(string argument) => StartupOptions.ResolvePath(argument, folder);

    [Fact]
    public void AFileIsAFile() {
        var path = WriteFile("a.cs");

        Resolve("a.cs").Should().Be(new OpenRequest(OpenRequestKind.File, path));
    }

    [Fact]
    public void ReadsTheLine() {
        var path = WriteFile("a.cs");

        Resolve("a.cs:12").Should().Be(new OpenRequest(OpenRequestKind.File, path, 12));
    }

    [Fact]
    public void ReadsTheLineAndTheColumn() {
        var path = WriteFile("a.cs");

        Resolve("a.cs:12:5").Should().Be(new OpenRequest(OpenRequestKind.File, path, 12, 5));
    }

    [Fact]
    public void NeverTakesADriveLettersColonForALine() {
        var path = WriteFile("a.cs");
        Path.IsPathFullyQualified(path).Should().BeTrue();
        path[1].Should().Be(':', "the test's folder is on a drive");

        Resolve(path + ":12:5").Should().Be(new OpenRequest(OpenRequestKind.File, path, 12, 5));
        Resolve(path + ":3").Should().Be(new OpenRequest(OpenRequestKind.File, path, 3));
        Resolve(path).Should().Be(new OpenRequest(OpenRequestKind.File, path));
    }

    [Fact]
    public void ResolvesRelativePathsAgainstTheCurrentFolder() {
        var path = WriteFile(Path.Combine("src", "b.cs"));
        var current = Path.Combine(folder, "docs");
        Directory.CreateDirectory(current);

        StartupOptions.ResolvePath(Path.Combine("..", "src", "b.cs") + ":7", current)
            .Should().Be(new OpenRequest(OpenRequestKind.File, path, 7));
        StartupOptions.ResolvePath(Path.Combine(".", "..", "src"), current)
            .Should().Be(new OpenRequest(OpenRequestKind.Folder, Path.Combine(folder, "src")));
    }

    [Fact]
    public void TakesAPathWithSpacesAsOne() {
        // The shell splits the command line; a quoted path with spaces comes as one argument.
        var path = WriteFile(Path.Combine("my files", "read me.txt"));

        Resolve(Path.Combine("my files", "read me.txt") + ":2:1").Should().Be(new OpenRequest(OpenRequestKind.File, path, 2, 1));
        Resolve("my files").Should().Be(new OpenRequest(OpenRequestKind.Folder, Path.Combine(folder, "my files")));
    }

    [Fact]
    public void AFolderIsAFolderWithoutItsTrailingSeparator() {
        Directory.CreateDirectory(Path.Combine(folder, "project"));

        Resolve("project" + Path.DirectorySeparatorChar)
            .Should().Be(new OpenRequest(OpenRequestKind.Folder, Path.Combine(folder, "project")));
        Resolve("project:12").Should().Be(new OpenRequest(OpenRequestKind.Folder, Path.Combine(folder, "project")));
    }

    [Fact]
    public void AMissingFileInAFolderThatIsThereIsANewFile() {
        var path = Path.Combine(folder, "new.cs");

        Resolve("new.cs").Should().Be(new OpenRequest(OpenRequestKind.NewFile, path));
        Resolve("new.cs:4:2").Should().Be(new OpenRequest(OpenRequestKind.NewFile, path, 4, 2));
        File.Exists(path).Should().BeFalse("nothing is written until the user saves");
    }

    // An empty document in its place would say that it isn't there.
    [Fact]
    public void AFileThatCantBeLookedAtIsNoNewFile() {
        var path = WriteFile(Path.Combine("barred", "a.cs"));

        using (new DeniedFolder(Path.GetDirectoryName(path)!)) {
            Resolve(path).Should().Be(new OpenRequest(OpenRequestKind.File, path));
            Resolve(path + ":4:2").Should().Be(new OpenRequest(OpenRequestKind.File, path, 4, 2));
        }
    }

    [Fact]
    public void AFileInAMissingFolderCantBeOpened() {
        var path = Path.Combine(folder, "nowhere", "new.cs");

        Resolve(Path.Combine("nowhere", "new.cs") + ":3").Should().Be(new OpenRequest(OpenRequestKind.Missing, path));
    }

    [Fact]
    public void AMissingFolderCantBeOpened() {
        Resolve("nowhere" + Path.DirectorySeparatorChar)
            .Should().Be(new OpenRequest(OpenRequestKind.Missing, Path.Combine(folder, "nowhere")));
    }

    [Fact]
    public void APathThereAsTypedWinsOverALine() {
        // On Windows a name can't hold a colon, so a path there as typed with a colon and a number is an
        // NTFS stream of the file; elsewhere (the agent, Phase 5) it's a file named so.
        var path = WriteFile("notes.txt");
        File.WriteAllText(path + ":12", "a stream");

        Resolve("notes.txt:12").Should().Be(new OpenRequest(OpenRequestKind.File, path + ":12"));
        Resolve("notes.txt:13").Should().Be(new OpenRequest(OpenRequestKind.File, path, 13));
    }

    [Theory]
    [InlineData("a.cs:0", 1, null)]
    [InlineData("a.cs:0:0", 1, 1)]
    [InlineData("a.cs:99999999999", Int32.MaxValue, null)]
    [InlineData("a.cs:2:99999999999", 2, Int32.MaxValue)]
    public void TakesLinesAndColumnsToWhatTheyCanBe(string argument, int line, int? column) {
        var path = WriteFile("a.cs");

        Resolve(argument).Should().Be(new OpenRequest(OpenRequestKind.File, path, line, column));
    }

    [Fact]
    public void ASingleLetterBeforeALineIsAFileName() {
        var path = WriteFile("a");

        Resolve("a:12").Should().Be(new OpenRequest(OpenRequestKind.File, path, 12));
    }

    [Fact]
    public void ResolvesEveryPathInOrder() {
        var path = WriteFile("a.cs");

        StartupOptions.Resolve(["a.cs:2", "nowhere" + Path.DirectorySeparatorChar], folder).Should().Equal(
            new OpenRequest(OpenRequestKind.File, path, 2),
            new OpenRequest(OpenRequestKind.Missing, Path.Combine(folder, "nowhere"))
        );
    }
    [Fact]
    public void NothingOpensTheWindow() {
        var options = StartupOptions.Parse([]);

        options.Should().BeEquivalentTo(new StartupOptions(false, false, false, OutputPath: null));
        options.IsCheckRun.Should().BeFalse();
        options.Paths.Should().BeEmpty();
        options.InstanceName.Should().BeNull();
        options.IsSeparateInstance.Should().BeFalse();
    }

    [Fact]
    public void ReadsTheSmokeRun() {
        var options = StartupOptions.Parse(["--smoke"]);

        options.IsSmoke.Should().BeTrue();
        options.IsCheckRun.Should().BeTrue();
    }

    [Fact]
    public void ReadsTheMeasurementsAndTheirFileInAnyOrder() {
        StartupOptions.Parse(["--measure-coloring", "--out", "a.json"])
            .Should().BeEquivalentTo(new StartupOptions(false, IsMeasuringColoring: true, false, OutputPath: "a.json"));
        StartupOptions.Parse(["--out", "a.json", "--measure-coloring"]).OutputPath.Should().Be("a.json");
    }

    [Fact]
    public void ReadsTheSearchMeasurementsAsACheckRun() {
        var options = StartupOptions.Parse(["--measure-search", "--out", "a.json"]);

        options.Should().BeEquivalentTo(new StartupOptions(false, false, IsMeasuringSearch: true, OutputPath: "a.json"));
        options.IsCheckRun.Should().BeTrue("it never claims the instance, nor touches the user's files");
    }

    [Fact]
    public void HasNoOutputFileWhenOutEndsTheCommandLine() {
        var options = StartupOptions.Parse(["--measure-coloring", "--out"]);

        options.IsMeasuringColoring.Should().BeTrue();
        options.OutputPath.Should().BeNull("the measurer then fails, naming --out");
    }

    [Fact]
    public void IgnoresOptionsItDoesNotKnowAndTakesTheRestForPaths() {
        var options = StartupOptions.Parse(["--smokes", "file.cs", "--wait", @"C:\my folder", "-x"]);

        options.IsCheckRun.Should().BeFalse();
        options.Paths.Should().Equal("file.cs", @"C:\my folder", "-x");
    }

    [Fact]
    public void TheValuesOfOptionsAreNoPaths() {
        var options = StartupOptions.Parse(["a.cs", "--out", "b.json", "--instance", "Tests.One", "c.cs"]);

        options.Paths.Should().Equal("a.cs", "c.cs");
        options.OutputPath.Should().Be("b.json");
        options.InstanceName.Should().Be("Tests.One");
        options.IsSeparateInstance.Should().BeTrue();
    }

    [Fact]
    public void InstanceWithNothingAfterItNamesNone() {
        StartupOptions.Parse(["a.cs", "--instance"]).InstanceName.Should().BeNull();
    }

    [Fact]
    public void ChecksKeepTheirPathsButStayChecks() {
        // A check run never claims the instance (Program), whatever else the command line holds.
        var options = StartupOptions.Parse(["--smoke", "a.cs"]);

        options.IsCheckRun.Should().BeTrue();
        options.Paths.Should().Equal("a.cs");
    }

    [Fact]
    public void ReadsTheVersionOptionButNotAsAnotherOptionsValue() {
        StartupOptions.Parse(["--version"]).IsVersion.Should().BeTrue();
        StartupOptions.Parse(["a.cs", "--version"]).IsVersion.Should().BeTrue();
        StartupOptions.Parse(["--out", "--version"]).IsVersion.Should().BeFalse();
        StartupOptions.Parse(["version"]).IsVersion.Should().BeFalse();
    }

    [Fact]
    public void ReadsTheFileAssociationsOptionAloneOrWithFiles() {
        var alone = StartupOptions.Parse(["--file-associations"]);
        alone.IsForFileAssociations.Should().BeTrue();
        alone.Paths.Should().BeEmpty();
        alone.IsCheckRun.Should().BeFalse();

        var withFiles = StartupOptions.Parse(["a.cs", "--file-associations", "b.cs"]);
        withFiles.IsForFileAssociations.Should().BeTrue();
        withFiles.Paths.Should().Equal("a.cs", "b.cs");

        StartupOptions.Parse(["--instance", "--file-associations"]).IsForFileAssociations.Should().BeFalse("it's the name");
        StartupOptions.Parse(["a.cs"]).IsForFileAssociations.Should().BeFalse();
    }

    [Fact]
    public void RejectsNull() {
        var parse = () => StartupOptions.Parse(null!);

        parse.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    // A check run that ended its event loop cleanly exits with the check's result.
    [InlineData(true, ExitCode.Success, ExitCode.Error, ExitCode.Error)]
    [InlineData(true, ExitCode.Success, ExitCode.Success, ExitCode.Success)]
    // A loop that failed fails the run, whatever the check said.
    [InlineData(true, ExitCode.Error, ExitCode.Success, ExitCode.Error)]
    // The window's run exits with its loop's result.
    [InlineData(false, ExitCode.Success, ExitCode.Error, ExitCode.Success)]
    [InlineData(false, ExitCode.Error, ExitCode.Error, ExitCode.Error)]
    public void ExitsWithTheChecksResultOnlyAfterACleanCheckRun(
        bool isSmoke,
        int loopResult,
        int runResult,
        int expected
    ) {
        StartupOptions options = new(isSmoke, false, false, OutputPath: null);

        options.GetExitCode(loopResult, runResult).Should().Be(expected);
    }

    [Theory]
    // "C:\my folder\" and "C:\", as Windows programs read them.
    [InlineData("C:\\my folder\"", "C:\\my folder\\")]
    [InlineData("C:\"", "C:\\")]
    [InlineData("C:\\my folder\\", "C:\\my folder\\")]
    public void ReadsAFolderTypedInQuotesWithABackslashAtItsEnd(string argument, string expected) =>
        StartupOptions.Parse([argument]).Paths.Should().Equal(expected);
}
