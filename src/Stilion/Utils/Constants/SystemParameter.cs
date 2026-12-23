namespace Oire.Stilion.Utils.Constants;

/// <summary>
/// The <c>SystemParametersInfoW</c> actions and flags, from <c>WinUser.h</c>, that the theme reads
/// Windows' high contrast setting through.
/// </summary>
internal static class SystemParameter {
    /// <summary>
    /// <c>SPI_GETHIGHCONTRAST</c> (<c>WinUser.h</c>): fills the <c>HIGHCONTRASTW</c> in <c>pvParam</c>
    /// with the high contrast setting.
    /// </summary>
    public const uint GetHighContrast = 0x0042;

    /// <summary><c>HCF_HIGHCONTRASTON</c> (<c>WinUser.h</c>): high contrast is on.</summary>
    public const uint HighContrastOn = 0x00000001;
}
