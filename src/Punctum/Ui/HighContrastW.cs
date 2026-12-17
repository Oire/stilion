using System.Runtime.InteropServices;

namespace Oire.Punctum.Ui;

/// <summary>
/// <c>HIGHCONTRASTW</c> (<c>WinUser.h</c>): Windows' high contrast setting, as
/// <c>SystemParametersInfoW</c> with <c>SPI_GETHIGHCONTRAST</c> fills it.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct HighContrastW {
    /// <summary><c>cbSize</c>: the structure's size in bytes, set before the call.</summary>
    public uint Size;

    /// <summary><c>dwFlags</c>: <c>HCF_HIGHCONTRASTON</c> among others.</summary>
    public uint Flags;

    /// <summary><c>lpszDefaultScheme</c>: the scheme's name, which the system owns.</summary>
    public nint DefaultScheme;
}
