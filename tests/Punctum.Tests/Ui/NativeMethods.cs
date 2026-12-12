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

    /// <summary>
    /// <c>OpenClipboard</c> (<c>WinUser.h</c>): opens the clipboard, for no window when
    /// <paramref name="owner"/> is 0; false when another window has it open.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool OpenClipboard(nint owner);

    /// <summary><c>EmptyClipboard</c> (<c>WinUser.h</c>): empties the clipboard, which must be open.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EmptyClipboard();

    /// <summary><c>CloseClipboard</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseClipboard();
}
