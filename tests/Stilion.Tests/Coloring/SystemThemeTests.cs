using AwesomeAssertions;
using Oire.Stilion.Coloring;

namespace Oire.Stilion.Tests.Coloring;

/// <summary>
/// What Windows shows, as the theme follows it. Tests never change the machine's theme or high
/// contrast: they read it, and give the window a system theme of their own
/// (<see cref="Ui.MainWindow.ReadSystemTheme"/>).
/// </summary>
public sealed class SystemThemeTests {
    [Fact]
    public async Task ReadsWhatWindowsShowsNow() {
        var theme = await Gui.Run(SystemTheme.Read);

        Enum.IsDefined(theme.Kind).Should().BeTrue();
        theme.WindowColor.Should().BeInRange(0, 0xFFFFFF, "it's a COLORREF");
        theme.WindowTextColor.Should().BeInRange(0, 0xFFFFFF, "it's a COLORREF");
        if (theme.Kind == SystemThemeKind.HighContrast) {
            ThemeColors.ContrastRatio(theme.WindowTextColor, theme.WindowColor)
                .Should().BeGreaterThan(3, "a high contrast theme's text stands out from its windows");
        }
    }

    [Theory]
    [InlineData(0x000000, true)]
    [InlineData(0x1E1E1E, true)]
    [InlineData(0x3C0000, true)]
    [InlineData(0xFFFFFF, false)]
    [InlineData(0xEFFAFF, false)]
    [InlineData(0x808080, false)]
    public void TellsADarkWindowFromALightOne(int windowColor, bool isDark) =>
        new SystemTheme(SystemThemeKind.HighContrast, 0, windowColor).IsWindowDark.Should().Be(isDark);
}
