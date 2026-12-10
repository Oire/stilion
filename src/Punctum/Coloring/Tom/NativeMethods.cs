using System.Runtime.InteropServices;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// The Win32 functions the coloring calls on the text control.
/// </summary>
internal static partial class NativeMethods {
    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>), for a message that writes a pointer to <c>lParam</c>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, out nint lParam);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>), for a message that takes a <c>POINTL*</c> in <c>lParam</c>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, in PointL lParam);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>), for a message that takes a string in <c>lParam</c>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, string lParam);
}
