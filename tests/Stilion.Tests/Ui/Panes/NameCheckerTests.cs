using AwesomeAssertions;
using Oire.Stilion.Ui.Panes;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>The names the explorer refuses for a new or renamed file or folder, and why.</summary>
public sealed class NameCheckerTests {
    private const string ReservedCharacters = "A name can't contain any of these characters: \\ / : * ? \" < > |";

    [Theory]
    [InlineData("main.cs")]
    [InlineData(".gitignore")]
    [InlineData("New folder (2)")]
    [InlineData("CONSOLE.txt")]
    [InlineData("naïve – файл.md")]
    public void TakesANameWindowsTakes(string name) => NameChecker.Check(name, isWindows: true).Should().BeNull();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AsksForANameWhenThereIsNone(string name) =>
        NameChecker.Check(name, isWindows: true).Should().Be("Type a name.");

    [Theory]
    [InlineData("a:b")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("what?")]
    [InlineData("*.cs")]
    [InlineData("\"quoted\"")]
    [InlineData("<tag>")]
    [InlineData("a|b")]
    [InlineData("tab\there")]
    public void RefusesCharactersWindowsRefuses(string name) =>
        NameChecker.Check(name, isWindows: true).Should().Be(ReservedCharacters);

    [Theory]
    [InlineData("name.")]
    [InlineData("name ")]
    [InlineData("..")]
    public void RefusesANameEndingWithADotOrASpace(string name) =>
        NameChecker.Check(name, isWindows: true).Should().Be("A name can't end with a dot or a space.");

    [Theory]
    [InlineData("con", "CON")]
    [InlineData("NUL.txt", "NUL")]
    [InlineData("com1.tar.gz", "COM1")]
    [InlineData("lpt9", "LPT9")]
    public void RefusesTheNamesWindowsKeepsForDevices(string name, string device) =>
        NameChecker.Check(name, isWindows: true).Should().Be($"Windows reserves the name {device}. Choose another.");

    [Fact]
    public void ElsewhereRefusesASlashAndTheDotFoldersAlone() {
        NameChecker.Check("a:b?.txt", isWindows: false).Should().BeNull();
        NameChecker.Check("con", isWindows: false).Should().BeNull();
        NameChecker.Check("a/b", isWindows: false).Should().Be("A name can't contain a slash, or be a dot or two dots.");
        NameChecker.Check("..", isWindows: false).Should().Be("A name can't contain a slash, or be a dot or two dots.");
    }
}
