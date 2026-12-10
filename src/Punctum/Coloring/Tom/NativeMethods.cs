using System.Runtime.InteropServices;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// The Win32 functions the TOM coloring calls.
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
}
