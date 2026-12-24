using AwesomeAssertions;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Utils;

public sealed class AppFoldersTests: IDisposable {
    /// <summary>A folder of this test's own, holding both roots, so the user's folders are never touched.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "AppFoldersTests",
        Guid.NewGuid().ToString("N")
    );

    private string RoamingRoot => Path.Combine(folder, "Roaming");

    private string LocalRoot => Path.Combine(folder, "Local");

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void PutsTheSettingsFolderUnderTheRoamingRoot() =>
        new AppFolders(RoamingRoot, LocalRoot).Settings.Should().Be(Path.Combine(RoamingRoot, "Oire", "Stilion"));

    [Fact]
    public void PutsTheLocalFolderUnderTheLocalRoot() =>
        new AppFolders(RoamingRoot, LocalRoot).Local.Should().Be(Path.Combine(LocalRoot, "Oire", "Stilion"));

    [Fact]
    public void KeepsLogsAndTheSessionInTheLocalFolder() {
        AppFolders folders = new(RoamingRoot, LocalRoot);

        folders.Logs.Should().Be(Path.Combine(LocalRoot, "Oire", "Stilion", "logs"));
        folders.Session.Should().Be(Path.Combine(LocalRoot, "Oire", "Stilion", "session"));
    }

    [Fact]
    public void KeepsImportedThemesAndGrammarsInTheSettingsFolder() {
        AppFolders folders = new(RoamingRoot, LocalRoot);

        folders.Themes.Should().Be(Path.Combine(RoamingRoot, "Oire", "Stilion", "themes"));
        folders.Grammars.Should().Be(Path.Combine(RoamingRoot, "Oire", "Stilion", "grammars"));
    }

    // It's there only once the tool is, whole: a search looks for it.
    [Fact]
    public void KeepsEachToolsVersionInTheLocalFolderAndDoesntCreateIt() {
        new AppFolders(RoamingRoot, LocalRoot).GetToolFolder("ripgrep", "16.0.0")
            .Should().Be(Path.Combine(LocalRoot, "Oire", "Stilion", "tools", "ripgrep", "16.0.0"));

        Directory.Exists(folder).Should().BeFalse();
    }

    [Fact]
    public void CreatesNothingUntilAFolderIsAskedFor() {
        _ = new AppFolders(RoamingRoot, LocalRoot);

        Directory.Exists(folder).Should().BeFalse();
    }

    [Fact]
    public void CreatesEachFolderWhenFirstAskedFor() {
        AppFolders folders = new(RoamingRoot, LocalRoot);

        string[] paths = [
            folders.Settings, folders.Local, folders.Logs, folders.Session, folders.Themes, folders.Grammars,
        ];

        paths.Should().AllSatisfy(path => Directory.Exists(path).Should().BeTrue(path));
    }

    [Fact]
    public void CreatesOnlyTheFolderAskedFor() {
        AppFolders folders = new(RoamingRoot, LocalRoot);

        _ = folders.Logs;

        Directory.Exists(Path.Combine(LocalRoot, "Oire", "Stilion", "session")).Should().BeFalse();
        Directory.Exists(RoamingRoot).Should().BeFalse();
    }

    [Fact]
    public void CreatesAFolderAgainAfterItWasDeleted() {
        AppFolders folders = new(RoamingRoot, LocalRoot);
        Directory.Delete(folders.Logs);

        Directory.Exists(folders.Logs).Should().BeTrue();
    }

    [Fact]
    public void PutsACheckRunsFoldersInTheTemporaryFolder() {
        var folders = AppFolders.ForCheckRun();

        folders.Logs.Should().StartWith(Path.GetTempPath());
        folders.Settings.Should().StartWith(Path.GetTempPath());
    }

    [Theory]
    [InlineData("", "local")]
    [InlineData("roaming", "")]
    public void RejectsAnEmptyRoot(string roamingRoot, string localRoot) {
        var create = () => new AppFolders(roamingRoot, localRoot);

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RejectsANullRoot() {
        var create = () => new AppFolders(null!, LocalRoot);

        create.Should().Throw<ArgumentNullException>();
    }
}
