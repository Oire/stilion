using System.Runtime.CompilerServices;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using WxKit;
using SystemMethods = Oire.Punctum.Ui.NativeMethods;

namespace Oire.Punctum.Coloring;

/// <summary>
/// What Windows shows, as the theme follows it (<see cref="ThemeCatalog.Choose"/>): light, dark or
/// high contrast, and the colors of a window's text and background, which high contrast gives the
/// editor.
/// </summary>
/// <param name="Kind">Light, dark or high contrast.</param>
/// <param name="WindowTextColor">The system's window text color (<c>COLOR_WINDOWTEXT</c>), a <c>COLORREF</c>.</param>
/// <param name="WindowColor">The system's window color (<c>COLOR_WINDOW</c>), a <c>COLORREF</c>.</param>
internal sealed record SystemTheme(SystemThemeKind Kind, int WindowTextColor, int WindowColor) {
    private const int White = 0xFFFFFF;
    private const int Black = 0x000000;

    /// <summary>
    /// Whether the window color is dark: nearer black than white, as WCAG's contrast ratio measures
    /// it. A high contrast theme is light or dark by it.
    /// </summary>
    public bool IsWindowDark =>
        ThemeColors.ContrastRatio(WindowColor, White) > ThemeColors.ContrastRatio(WindowColor, Black);

    /// <summary>
    /// Reads what Windows shows now: high contrast (<c>SPI_GETHIGHCONTRAST</c>), or else the
    /// applications' light or dark setting, and the window colors (<c>GetSysColor</c>), which are
    /// the high contrast theme's while it's on. Must be called on the GUI thread.
    /// </summary>
    public static SystemTheme Read() {
        HighContrastW highContrast = new() { Size = (uint)Unsafe.SizeOf<HighContrastW>() };
        var isHighContrast =
            SystemMethods.SystemParametersInfo(SystemParameter.GetHighContrast, highContrast.Size, ref highContrast, 0)
            && (highContrast.Flags & SystemParameter.HighContrastOn) != 0;
        var kind = isHighContrast
            ? SystemThemeKind.HighContrast
            : SystemSettings.Appearance.AreAppsDark ? SystemThemeKind.Dark : SystemThemeKind.Light;

        // COLORREFs, 0x00BBGGRR, as the editor takes them.
        return new SystemTheme(
            kind,
            (int)SystemMethods.GetSysColor(SystemColorIndex.WindowText),
            (int)SystemMethods.GetSysColor(SystemColorIndex.Window)
        );
    }
}
