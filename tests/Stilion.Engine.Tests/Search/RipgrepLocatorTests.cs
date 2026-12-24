using AwesomeAssertions;
using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>
/// Where ripgrep is found, with files that only have its name, in folders of the test's own, and environment variables
/// that only the locator sees.
/// </summary>
public sealed class RipgrepLocatorTests: IDisposable {
    private static readonly string FileName = OperatingSystem.IsWindows() ? "rg.exe" : "rg";

    private static readonly string Platform = OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";

    private readonly string root = Directory.CreateTempSubdirectory("stilion-ripgrep-").FullName;
    private readonly Dictionary<string, string> variables = [];

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Program => Path.Combine(root, "repository", "src", "bin");

    private string Downloaded => Path.Combine(root, "tools", "ripgrep", "16.0.0");

    private string Development => Path.Combine(root, "repository", "artifacts", "tools", "ripgrep", Platform);

    /// <summary>Puts a ripgrep in <paramref name="folder"/>, and gives its path.</summary>
    private static string Put(string folder, string? name = null) {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name ?? FileName);
        File.WriteAllText(path, String.Empty);
        return path;
    }

    private RipgrepLocation Locate() => new RipgrepLocator(Downloaded, Program, variables.GetValueOrDefault).Locate();

    // Each place wins over all those after it: the one found goes away, and the next is found.
    [Fact]
    public void LooksInEachPlaceInOrder() {
        var other = Path.Combine(root, "other");
        var onPath = Path.Combine(root, "on path");
        string[] places = [Put(other, "my-ripgrep"), Put(Program), Put(Downloaded), Put(Development), Put(onPath)];
        variables[RipgrepLocator.PathVariable] = places[0];
        variables["PATH"] = onPath;

        foreach (var place in places) {
            Locate().Path.Should().Be(place);
            File.Delete(place);
        }

        Locate().Path.Should().BeNull();
    }

    [Fact]
    public void SaysWhereItLookedWhenThereIsNone() {
        var missing = Path.Combine(root, "missing", FileName);
        var onPath = Path.Combine(root, "on path");
        variables[RipgrepLocator.PathVariable] = missing;
        variables["PATH"] = onPath;

        var location = Locate();

        location.Path.Should().BeNull();
        location.LookedAt.Should().ContainInOrder(
            missing,
            Path.Combine(Program, FileName),
            Path.Combine(Downloaded, FileName),
            Path.Combine(Development, FileName),
            Path.Combine(onPath, FileName)
        ).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void LooksNoFurtherThanWhereItIs() {
        var path = Put(Program);

        Locate().LookedAt.Should().Equal(path);
    }

    [Fact]
    public void PassesOverADownloadedCopyOfAnotherVersion() {
        Put(Path.Combine(root, "tools", "ripgrep", "15.2.0"));

        Locate().Path.Should().BeNull();
    }

    [Fact]
    public void LooksForNoDownloadedCopyWithoutItsFolder() {
        var development = Put(Development);

        new RipgrepLocator(null, Program, variables.GetValueOrDefault).Locate().Path.Should().Be(development);
    }

    [Fact]
    public void TakesAnEmptyVariableForNone() {
        variables[RipgrepLocator.PathVariable] = String.Empty;
        var path = Put(Program);

        Locate().Path.Should().Be(path);
    }

    [Fact]
    public void LooksInEveryFolderOfPath() {
        var second = Path.Combine(root, "second");
        var path = Put(second);
        variables["PATH"] = String.Join(Path.PathSeparator, Path.Combine(root, "first"), $"\"{second}\"");

        Locate().Path.Should().Be(path);
    }

    // The current folder may be a project someone else wrote.
    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("bin")]
    public void LooksInNoFolderOfPathThatDependsOnTheCurrentOne(string folder) {
        var without = Locate().LookedAt;
        variables["PATH"] = folder;

        Locate().LookedAt.Should().Equal(without);
    }

    // Every user of a Windows computer may make a folder there.
    [Fact]
    public void NeverLooksAtTheRootOfADrive() =>
        Locate().LookedAt.Should().NotContain(
            Path.Combine(Path.GetPathRoot(root)!, "artifacts", "tools", "ripgrep", Platform, FileName)
        );

    [Fact]
    public void FindsTheRipgrepTheTestsUse() =>
        new RipgrepLocator(null, AppContext.BaseDirectory, static _ => null).Locate().Path.Should().NotBeNull(
            "the tests need ripgrep: run ./scripts/Get-Ripgrep.ps1"
        );
}
