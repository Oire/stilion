using System.Runtime.InteropServices;

namespace Oire.Punctum.Ui;

/// <summary>The Win32 functions the interface reads the keyboard through.</summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>GetKeyState</c> (<c>WinUser.h</c>): the state of a virtual key as of the keyboard message
    /// the thread took last, its high bit set (a negative value) while the key is down.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial short GetKeyState(int virtualKey);
}
