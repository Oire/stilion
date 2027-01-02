using System.Runtime.InteropServices;

namespace Oire.Stilion.Ui;

/// <summary>
/// The Win32 functions the interface reads the keyboard, the menus, dialogs, the input method, the high
/// contrast setting and the system's colors through, and finds out who has the clipboard with.
/// </summary>
internal static partial class NativeMethods {
    /// <summary>
    /// <c>GetKeyState</c> (<c>WinUser.h</c>): the state of a virtual key as of the keyboard message
    /// the thread took last, its high bit set (a negative value) while the key is down.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial short GetKeyState(int virtualKey);

    /// <summary><c>SendMessageW</c> (<c>WinUser.h</c>), for a tree's <c>TVM_HITTEST</c>, which fills in <paramref name="place"/>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessage(nint window, int message, nint parameter, ref TreeHitTest place);

    /// <summary><c>ImageList_Destroy</c> (<c>CommCtrl.h</c>, comctl32): frees an image list no control has anymore.</summary>
    [LibraryImport("comctl32.dll", EntryPoint = "ImageList_Destroy")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyImageList(nint images);

    /// <summary>
    /// <c>IsWindowEnabled</c> (<c>WinUser.h</c>): whether the window takes input; false while a modal dialog,
    /// one of wxWidgets' or of Windows', waits over it.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowEnabled(nint window);

    /// <summary>
    /// <c>GetLastActivePopup</c> (<c>WinUser.h</c>): the dialog open over the window, the one active last when there are
    /// several, or the window itself when it has none.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetLastActivePopup(nint window);

    /// <summary><c>SetForegroundWindow</c> (<c>WinUser.h</c>): makes the window the one the user works in, if Windows allows it.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint window);

    /// <summary>
    /// <c>OpenClipboard</c> (<c>WinUser.h</c>): opens the clipboard for <paramref name="owner"/>; false when
    /// another window has it open.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool OpenClipboard(nint owner);

    /// <summary><c>CloseClipboard</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseClipboard();

    /// <summary><c>GetClipboardSequenceNumber</c> (<c>WinUser.h</c>): a number that rises with each change of the clipboard.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetClipboardSequenceNumber();

    /// <summary><c>GetClipboardOwner</c> (<c>WinUser.h</c>): the window that last put something on the clipboard, or 0.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetClipboardOwner();

    /// <summary>
    /// <c>GetWindowThreadProcessId</c> (<c>WinUser.h</c>): the thread that created the window, and its process in
    /// <paramref name="processId"/>.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    /// <summary><c>GetCurrentThreadId</c> (<c>processthreadsapi.h</c>).</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetCurrentThreadId();

    /// <summary><c>GetGUIThreadInfo</c> (<c>WinUser.h</c>): a thread's active, focus and menu windows, and its modes.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);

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

    /// <summary>
    /// <c>ImmGetContext</c> (<c>imm.h</c>): the input method context of <paramref name="window"/>, or 0
    /// when it has none; give it back with <see cref="ImmReleaseContext"/>.
    /// </summary>
    [LibraryImport("imm32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint ImmGetContext(nint window);

    /// <summary><c>ImmReleaseContext</c> (<c>imm.h</c>): gives back what <see cref="ImmGetContext"/> took.</summary>
    [LibraryImport("imm32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ImmReleaseContext(nint window, nint context);

    /// <summary>
    /// <c>ImmGetCompositionStringW</c> (<c>imm.h</c>): with no buffer (<paramref name="buffer"/> 0,
    /// <paramref name="length"/> 0), the size in bytes of the composition string
    /// <paramref name="index"/> names, such as <c>GCS_COMPSTR</c>; 0 when nothing is being composed.
    /// </summary>
    [LibraryImport("imm32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int ImmGetCompositionStringW(nint context, uint index, nint buffer, uint length);
}
