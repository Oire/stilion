using System.Runtime.InteropServices;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// The Win32 functions the coloring tests call to read where the editor's caret and scroll position
/// are. A <c>POINT</c> comes back as the <see cref="Int64"/> its two <c>LONG</c>s make, X in the low
/// half: the test project marshals no struct of its own.
/// </summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>GetCaretPos</c> (<c>WinUser.h</c>): where the calling thread's caret is, in its window's
    /// client coordinates; false when the thread has none.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCaretPos(out long point);

    /// <summary>
    /// <c>SendMessageW</c> (<c>WinUser.h</c>), for a message that reads or writes a <c>POINT</c> at
    /// the pointer in <c>lParam</c>.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, ref long lParam);
}
