using AwesomeAssertions;
using ExitCode = Oire.Punctum.Utils.Constants.ExitCode;

namespace Oire.Punctum.Tests;

public sealed class SmokeTests: IDisposable {
    /// <summary>A folder of this test's own, so the real smoke failure file in %TEMP% is never touched.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "SmokeTests",
        Guid.NewGuid().ToString("N")
    );

    public SmokeTests() => Directory.CreateDirectory(folder);

    private string FailureFile => Path.Combine(folder, "punctum-smoke.txt");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void PassesWithTheBuiltInExpectations() {
        var exitCode = Smoke.Run(Smoke.BuiltInExpectations, FailureFile);

        exitCode.Should().Be(ExitCode.Success, File.Exists(FailureFile) ? File.ReadAllText(FailureFile) : "");
        File.Exists(FailureFile).Should().BeFalse();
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
    public void DeletesAFailureFileLeftByAnEarlierRun() {
        File.WriteAllText(FailureFile, "An earlier failure.");

        var exitCode = Smoke.Run(Smoke.BuiltInExpectations, FailureFile);

        exitCode.Should().Be(ExitCode.Success);
        File.Exists(FailureFile).Should().BeFalse();
    }

    [Fact]
    public void FailsAndNamesTheLineAndScopeOfAWrongExpectation() {
        SmokeExpectation wrong = new(4, "and goes on", "string.quoted.double.cs");

        var exitCode = Smoke.Run([.. Smoke.BuiltInExpectations, wrong], FailureFile);

        exitCode.Should().Be(ExitCode.Error);
        var failure = File.ReadAllText(FailureFile);
        failure.Should().Contain("Line 4").And.Contain("string.quoted.double.cs").And.Contain("comment.block.cs");
        // Only the wrong expectation failed.
        failure.Trim().Split('\n').Should().ContainSingle();
    }

    [Fact]
    public void FailsOnALineTheSampleDoesNotHave() {
        var exitCode = Smoke.Run([new(Smoke.Lines.Count + 1, "using", "keyword")], FailureFile);

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain($"Line {Smoke.Lines.Count + 1}").And.Contain("no such line");
    }

    [Fact]
    public void FailsOnTextTheLineDoesNotContain() {
        var exitCode = Smoke.Run([new(1, "namespace", "keyword")], FailureFile);

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain("Line 1").And.Contain("doesn't contain");
    }
}
