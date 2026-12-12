using System.Runtime.InteropServices;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// The Win32 functions the spike window's tests call to read the clipboard.
/// </summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>GetOpenClipboardWindow</c> (<c>WinUser.h</c>): the window that has the clipboard open, or
    /// 0 when it's closed or opened with no window.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetOpenClipboardWindow();

    /// <summary>
    /// <c>GetWindowThreadProcessId</c> (<c>WinUser.h</c>): the thread that created the window, and
    /// its process in <paramref name="processId"/>.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}
