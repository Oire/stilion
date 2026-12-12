using AwesomeAssertions;
using ExitCode = Oire.Punctum.Utils.Constants.ExitCode;

namespace Oire.Punctum.Tests;

public sealed class StartupOptionsTests {
    [Fact]
    public void NothingOpensTheWindow() {
        var options = StartupOptions.Parse([]);

        options.Should().Be(new StartupOptions(IsSmoke: false, IsMeasuringColoring: false, OutputPath: null));
        options.IsCheckRun.Should().BeFalse();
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
            .Should().Be(new StartupOptions(IsSmoke: false, IsMeasuringColoring: true, OutputPath: "a.json"));
        StartupOptions.Parse(["--out", "a.json", "--measure-coloring"]).OutputPath.Should().Be("a.json");
    }

    [Fact]
    public void HasNoOutputFileWhenOutEndsTheCommandLine() {
        var options = StartupOptions.Parse(["--measure-coloring", "--out"]);

        options.IsMeasuringColoring.Should().BeTrue();
        options.OutputPath.Should().BeNull("the measurer then fails, naming --out");
    }

    [Fact]
    public void IgnoresWhatItDoesNotKnow() {
        StartupOptions.Parse(["--smokes", "file.cs"]).Should().Be(new StartupOptions(false, false, null));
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
        StartupOptions options = new(isSmoke, IsMeasuringColoring: false, OutputPath: null);

        options.GetExitCode(loopResult, runResult).Should().Be(expected);
    }
}
