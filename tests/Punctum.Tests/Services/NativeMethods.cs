using System.Runtime.InteropServices;

namespace Oire.Punctum.Tests.Services;

/// <summary>
/// The Win32 functions the session tests call: a message-only window of their own for the end of
/// the session to be told to, and messages sent to it or to a main window.
/// </summary>
internal static partial class NativeMethods {
    /// <summary><c>HWND_MESSAGE</c> (<c>WinUser.h</c>): the parent of a message-only window.</summary>
    internal const nint MessageOnlyParent = -3;

    /// <summary>
    /// <c>CreateWindowExW</c> (<c>WinUser.h</c>): a window of the class <paramref name="className"/>;
    /// 0 when it couldn't be made.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint CreateWindowEx(
        int exStyle,
        string className,
        string? windowName,
        int style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter
    );

    /// <summary><c>DestroyWindow</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyWindow(nint window);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
