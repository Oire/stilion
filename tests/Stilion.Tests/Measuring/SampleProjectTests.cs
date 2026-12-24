using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Measuring;

namespace Oire.Stilion.Tests.Measuring;

/// <summary>
/// The project search is measured in, made in the system's temporary folder, outside this repository: its own
/// <c>.gitignore</c> has to work there, where the measurements run.
/// </summary>
public sealed class SampleProjectTests: IDisposable {
    private const int FileCount = 120;

    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        "SampleProjectTests-" + Guid.NewGuid().ToString("N")
    );

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task HasTheFilesAskedForAndHidesOneFolderFromSearch() {
        SampleProject.Create(folder, FileCount);

        List<string> listed = [];
        await using LocalWorkspace workspace = new(folder, ripgrep: TestRipgrep.Require());
        await foreach (var batch in workspace.ListFilesAsync([], TestContext.Current.CancellationToken)) {
            listed.AddRange(batch);
        }

        listed.Should().HaveCount(FileCount + 1).And.Contain(".gitignore");
        listed.Should().NotContain(path => path.StartsWith(SampleProject.HiddenFolder, StringComparison.Ordinal));
        listed.Select(Path.GetExtension).Distinct().Should().BeEquivalentTo([".gitignore", ".cs", ".php", ".cpp", ".js"]);
        listed.Should().Contain(path => path.Count(character => character == Path.DirectorySeparatorChar) == 4, "folders are nested");
        var hidden = Directory.GetFiles(Path.Combine(folder, SampleProject.HiddenFolder), "*", SearchOption.AllDirectories);
        hidden.Should().HaveCount(FileCount / 10);
        hidden.Should().OnlyContain(path => File.ReadAllText(path).Contains(SampleProject.RareWord));
    }

    [Fact]
    public async Task HasTheRareWordOnce() {
        SampleProject.Create(folder, FileCount);

        await using LocalWorkspace workspace = new(folder, ripgrep: TestRipgrep.Require());
        SearchSummary? summary = null;
        var batches = workspace.SearchAsync(new(SampleProject.RareWord), [], TestContext.Current.CancellationToken);
        await foreach (var batch in batches) {
            summary = batch.Summary;
        }

        summary!.ResultCount.Should().Be(1);
    }

    [Fact]
    public void IsTheSameEachTime() {
        var first = Path.Combine(folder, "first");
        var second = Path.Combine(folder, "second");

        SampleProject.Create(first, FileCount);
        SampleProject.Create(second, FileCount);

        ReadAll(second).Should().Equal(ReadAll(first));
    }

    [Fact]
    public void RefusesAFolderThatHoldsSomethingAndNoFiles() {
        Directory.CreateDirectory(folder);
        SampleProject.Create(Path.Combine(folder, "empty"), 1);

        var overOther = () => SampleProject.Create(folder, FileCount);
        var none = () => SampleProject.Create(Path.Combine(folder, "none"), 0);

        overOther.Should().Throw<ArgumentException>().WithParameterName("folder");
        none.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("fileCount");
        Directory.GetFileSystemEntries(folder).Should().ContainSingle();
    }

    private static IEnumerable<(string Path, string Text)> ReadAll(string root) => Directory
        .EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(path => (Path.GetRelativePath(root, path), File.ReadAllText(path)));
}
