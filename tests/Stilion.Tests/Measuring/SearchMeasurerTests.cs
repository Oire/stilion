using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Measuring;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion.Tests.Measuring;

/// <summary>
/// A short measurement run in a small sample project, with no GUI thread. It checks that every field is written and
/// that the project goes, never how fast anything is.
/// </summary>
public sealed class SearchMeasurerTests: IDisposable {
    private const int FileCount = 60;
    private const int RunCount = 2;

    /// <summary>A folder of this test's own, so what the measurer leaves behind shows.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        "SearchMeasurerTests-" + Guid.NewGuid().ToString("N")
    );

    public SearchMeasurerTests() => Directory.CreateDirectory(TemporaryFolder);

    private string TemporaryFolder => Path.Combine(folder, "temp");

    private string FailureFile => Path.Combine(folder, CommandLine.MeasureSearchFailureFileName);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task AShortRunWritesEveryMeasurementAndDeletesTheProject() {
        new RipgrepLocator().Locate().Path.Should().NotBeNull("this test needs ripgrep: run ./scripts/Get-Ripgrep.ps1 once");
        var output = Path.Combine(folder, "out", "search.json");
        await File.WriteAllTextAsync(FailureFile, "stale", TestContext.Current.CancellationToken);

        var exitCode = await RunAsync(output, new RipgrepLocator());

        exitCode.Should().Be(ExitCode.Success, File.Exists(FailureFile) ? File.ReadAllText(FailureFile) : "");
        File.Exists(FailureFile).Should().BeFalse();
        Directory.GetFileSystemEntries(TemporaryFolder).Should().BeEmpty("the project was deleted");
        var json = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        MeasurementsJson.ShouldBeFilled(json);
        var measurements = SearchMeasurer.FromJson(json);
        SearchMeasurer.ToJson(measurements).Should().Be(json, "the JSON round-trips through MeasurementsJsonContext");
        measurements.IsNativeAot.Should().BeFalse("the tests run under the JIT");
        measurements.Ripgrep.Should().Be(new RipgrepLocator().Locate().Path);
        measurements.FileCount.Should().Be(FileCount);
        measurements.ListingMs.Should().HaveCount(RunCount).And.OnlyContain(timing => timing > 0);
        measurements.Searches.Select(search => search.Kind).Should().Equal(Enum.GetValues<SearchKind>());
        foreach (var search in measurements.Searches) {
            search.ResultCount.Should().BePositive($"{search.Kind} finds something");
            search.IsLimitReached.Should().BeFalse();
            search.FirstResultMs.Should().HaveCount(RunCount).And.OnlyContain(timing => timing > 0);
            search.EndMs.Should().HaveCount(RunCount);
            search.EndMs.Zip(search.FirstResultMs).Should().OnlyContain(pair => pair.First >= pair.Second);
        }

        measurements.Searches.Single(search => search.Kind == SearchKind.RareWord).ResultCount
            .Should().Be(1, "the hidden folder, which has the word too, isn't searched");
    }

    [Fact]
    public async Task FailsWithoutAnOutputFile() {
        var exitCode = await RunAsync(null, new RipgrepLocator());

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain("--measure-search needs --out");
        Directory.GetFileSystemEntries(TemporaryFolder).Should().BeEmpty();
    }

    [Fact]
    public async Task AFailureIsWrittenAndTheProjectDeleted() {
        var output = Path.Combine(folder, "search.json");
        // Nothing beside the program or above it, and no variable to read: no ripgrep anywhere.
        RipgrepLocator none = new(null, folder, static _ => null);

        var exitCode = await RunAsync(output, none);

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain("Measuring search failed").And.Contain("ripgrep wasn't found");
        File.Exists(output).Should().BeFalse();
        Directory.GetFileSystemEntries(TemporaryFolder).Should().BeEmpty("the project was deleted");
    }

    // Timings of a search that looks into other files than it should would say nothing about the budget.
    [Fact]
    public async Task FailsWhenTheHiddenFolderIsSearched() {
        var project = Path.Combine(folder, "project");
        SampleProject.Create(project, FileCount);
        Directory.Delete(Path.Combine(project, ".git"));

        var measure = () => SearchMeasurer.MeasureAsync(project, FileCount, RunCount, new RipgrepLocator());

        (await measure.Should().ThrowAsync<InvalidOperationException>()).WithMessage($"*{SampleProject.RareWord}*not 1.");
    }

    [Fact]
    public async Task FailsWhenOtherFilesAreListed() {
        var project = Path.Combine(folder, "project");
        SampleProject.Create(project, FileCount);

        var measure = () => SearchMeasurer.MeasureAsync(project, FileCount + 1, RunCount, new RipgrepLocator());

        (await measure.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage($"The project lists {FileCount + 1} files, not {FileCount + 2}.");
    }

    private Task<int> RunAsync(string? output, RipgrepLocator ripgrep) =>
        SearchMeasurer.RunAsync(FileCount, RunCount, output, FailureFile, TemporaryFolder, ripgrep);
}
