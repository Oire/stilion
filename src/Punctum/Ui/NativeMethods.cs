using System.Runtime.InteropServices;

namespace Oire.Punctum.Ui;

/// <summary>
/// The Win32 functions the interface reads the keyboard, the high contrast setting, the system's
/// colors and the installed fonts through.
/// </summary>
internal static unsafe partial class NativeMethods {
    /// <summary>
    /// <c>GetKeyState</c> (<c>WinUser.h</c>): the state of a virtual key as of the keyboard message
    /// the thread took last, its high bit set (a negative value) while the key is down.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial short GetKeyState(int virtualKey);

    /// <summary>
    /// <c>SystemParametersInfoW</c> (<c>WinUser.h</c>) with a <c>HIGHCONTRASTW</c>, for
    /// <c>SPI_GETHIGHCONTRAST</c>.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SystemParametersInfo(uint action, uint parameter, ref HighContrastW value, uint update);

    /// <summary><c>GetSysColor</c> (<c>WinUser.h</c>): a system color as a <c>COLORREF</c>.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetSysColor(int index);

    /// <summary><c>GetDC</c> (<c>WinUser.h</c>): the screen's device context, given 0.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetDC(nint window);

    /// <summary><c>ReleaseDC</c> (<c>WinUser.h</c>): gives back what <see cref="GetDC"/> took.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int ReleaseDC(nint window, nint deviceContext);

    /// <summary>
    /// <c>EnumFontFamiliesExW</c> (<c>wingdi.h</c>): calls <paramref name="callback"/> for each font
    /// matching <paramref name="font"/>'s face name and character set, until it returns 0, and
    /// returns what it returned last.
    /// </summary>
    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int EnumFontFamiliesExW(
        nint deviceContext,
        LogFontW* font,
        delegate* unmanaged<LogFontW*, void*, uint, nint, int> callback,
        nint parameter,
        uint flags
    );
}
