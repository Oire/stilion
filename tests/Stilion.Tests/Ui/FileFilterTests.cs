using AwesomeAssertions;
using Oire.Stilion.Ui;

namespace Oire.Stilion.Tests.Ui;

/// <summary>The kinds of file the file dialogs offer, as wxWidgets reads them.</summary>
public sealed class FileFilterTests {
    [Fact]
    public void AKindShowsItsPatternsAfterItsName() {
        FileFilter.For("VS Code themes", "*.json", "*.vsix").Should().Be("VS Code themes (*.json, *.vsix)|*.json;*.vsix");
        FileFilter.AllFiles.Should().Be("All files (*.*)|*.*");
    }

    [Fact]
    public void KindsAreJoinedInOrder() =>
        FileFilter.Join(FileFilter.For("Extensions", "*.vsix"), FileFilter.AllFiles)
            .Should().Be("Extensions (*.vsix)|*.vsix|All files (*.*)|*.*");

    [Fact]
    public void AKindNeedsAPattern() {
        var make = static () => FileFilter.For("Nothing");

        make.Should().Throw<ArgumentException>();
    }
}
