using AwesomeAssertions;
using Oire.Stilion.Ui.Commands;

namespace Oire.Stilion.Tests.Ui.Commands;

public sealed class MenuTextTests {
    [Theory]
    [InlineData("&File", "File")]
    [InlineData("Save &As...", "Save As")]
    [InlineData("C&R (classic Mac OS)", "CR (classic Mac OS)")]
    [InlineData("Find && &Replace...", "Find & Replace")]
    [InlineData("Plain", "Plain")]
    [InlineData("Ends with&", "Ends with")]
    [InlineData("", "")]
    public void NamesACommandWithoutItsMnemonicAndDots(string label, string name) => MenuText.NameOf(label).Should().Be(name);

    [Theory]
    [InlineData("a & b...txt")]
    [InlineData("&&")]
    public void GivesBackANameEscaped(string name) => MenuText.NameOf(MenuText.Escape(name)).Should().Be(name);
}
