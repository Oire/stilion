using System.Runtime.InteropServices;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The Win32 functions the interface tests call: the editor's to read the clipboard and press keys,
/// the announcers' to tell whether a screen reader is running, word wrap's to find the caret and the scroll bars.
/// </summary>
internal static partial class NativeMethods {
    /// <summary><c>SPI_GETSCREENREADER</c> (<c>WinUser.h</c>): whether a screen reader is running.</summary>
    private const uint SpiGetScreenReader = 0x0046;

    /// <summary>
    /// Whether a screen reader says it's running: <c>SPI_GETSCREENREADER</c>, which JAWS, NVDA and
    /// Narrator set.
    /// </summary>
    internal static bool IsScreenReaderRunning() =>
        SystemParametersInfo(SpiGetScreenReader, 0, out var running, 0) && running != 0;

    /// <summary>
    /// <c>SystemParametersInfoW</c> (<c>WinUser.h</c>), for a setting that comes back as a
    /// <c>BOOL</c> in <paramref name="value"/>.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint parameter, out int value, uint winIni);

    /// <summary>How many GDI objects, such as bitmaps, this process has: <c>GetGuiResources</c> with <c>GR_GDIOBJECTS</c>.</summary>
    internal static int CountGdiObjects() => GetGuiResources(CurrentProcess, 0);

    /// <summary>What <c>GetCurrentProcess</c> (<c>processthreadsapi.h</c>) gives: this process.</summary>
    private const nint CurrentProcess = -1;

    /// <summary><c>GetGuiResources</c> (<c>WinUser.h</c>): how many GDI (0) or USER (1) objects a process has.</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetGuiResources(nint process, int kind);

    /// <summary>
    /// <c>SendMessageTimeoutW</c> (<c>WinUser.h</c>): sends a message, and waits for its answer no longer than
    /// <paramref name="milliseconds"/>; 0 when none came.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SendMessageTimeout(
        nint window,
        uint message,
        nint wParam,
        nint lParam,
        uint flags,
        uint milliseconds,
        out nint result
    );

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

    /// <summary>
    /// <c>EnumClipboardFormats</c> (<c>WinUser.h</c>): the format after <paramref name="format"/> on
    /// the open clipboard, the first after 0; 0 after the last.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint EnumClipboardFormats(uint format);

    /// <summary>
    /// <c>GetClipboardFormatNameW</c> (<c>WinUser.h</c>): a registered format's name, written to
    /// <paramref name="name"/>; how many characters it has, 0 for a standard format.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "GetClipboardFormatNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int GetClipboardFormatName(uint format, [Out] char[] name, int maxCount);

    /// <summary><c>GetClipboardData</c> (<c>WinUser.h</c>): the open clipboard's data in <paramref name="format"/>, or 0.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetClipboardData(uint format);

    /// <summary>
    /// <c>SetClipboardData</c> (<c>WinUser.h</c>): puts <paramref name="memory"/> on the open clipboard
    /// in <paramref name="format"/>, which owns it from then on; 0 when it refused.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint SetClipboardData(uint format, nint memory);

    /// <summary><c>GlobalAlloc</c> (<c>WinBase.h</c>): global memory, as the clipboard takes it.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GlobalAlloc(uint flags, nuint bytes);

    /// <summary><c>GlobalLock</c> (<c>WinBase.h</c>): where global memory's bytes are, until <see cref="GlobalUnlock"/>.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GlobalLock(nint memory);

    /// <summary><c>GlobalUnlock</c> (<c>WinBase.h</c>).</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GlobalUnlock(nint memory);

    /// <summary><c>GlobalSize</c> (<c>WinBase.h</c>): how many bytes global memory holds.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nuint GlobalSize(nint memory);

    /// <summary><c>GlobalFree</c> (<c>WinBase.h</c>): frees global memory the clipboard didn't take.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GlobalFree(nint memory);

    /// <summary>
    /// <c>GetKeyboardState</c> (<c>WinUser.h</c>): the calling thread's state of every virtual key,
    /// as <c>GetKeyState</c> reads it.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetKeyboardState([Out] byte[] keyState);

    /// <summary>
    /// <c>SetKeyboardState</c> (<c>WinUser.h</c>): sets the calling thread's state of every virtual
    /// key, which <c>GetKeyState</c> reads from then on.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetKeyboardState(byte[] keyState);

    /// <summary><c>GetCurrentThreadId</c> (<c>processthreadsapi.h</c>).</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetCurrentThreadId();

    /// <summary>
    /// <c>FindWindowExW</c> (<c>WinUser.h</c>): the first top-level window, after
    /// <paramref name="after"/>, of the class and with the title given, or 0.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);

    /// <summary><c>WS_VISIBLE</c> (<c>WinUser.h</c>): the window is shown.</summary>
    private const long WsVisible = 0x10000000;

    /// <summary>Whether the top-level <paramref name="window"/> is shown, by its own style.</summary>
    /// <remarks>
    /// Not <c>IsWindowVisible</c>, which asks the desktop's window too: in the window station
    /// <c>scripts/Test-App.ps1</c> runs the tests in, that one is hidden, so no window would be visible.
    /// </remarks>
    internal static bool IsShown(nint window) => (GetWindowLongPtr(window, GwlStyle) & WsVisible) != 0;

    /// <summary>
    /// <c>IsWindowEnabled</c> (<c>WinUser.h</c>): whether the window takes input; a modal loop
    /// disables the windows other than its dialog.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowEnabled(nint window);

    /// <summary>
    /// <c>InternalGetWindowText</c> (<c>WinUser.h</c>): a window's title, read without asking the window, whose thread
    /// may take no message; how many characters it has.
    /// </summary>
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int InternalGetWindowText(nint window, [Out] char[] title, int maxCount);

    /// <summary><c>PostMessageW</c> (<c>WinUser.h</c>): queues a message for a window, from any thread.</summary>
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(nint window, int message, nint wParam, nint lParam);

    /// <summary><c>PostThreadMessageW</c> (<c>WinUser.h</c>): queues a message for a thread, no window's.</summary>
    [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostThreadMessage(uint threadId, int message, nint wParam, nint lParam);

    /// <summary>
    /// <c>GetMessageW</c> (<c>WinUser.h</c>): waits for the thread's next message and takes it.
    /// <paramref name="message"/> is a <c>MSG</c>, six 64-bit values: the window, then the message in the lower half
    /// of the second.
    /// </summary>
    [LibraryImport("user32.dll", EntryPoint = "GetMessageW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int GetMessage([Out] long[] message, nint window, uint first, uint last);

    /// <summary><c>DispatchMessageW</c> (<c>WinUser.h</c>): gives a message of <see cref="GetMessage"/> to its window.</summary>
    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint DispatchMessage(long[] message);

    /// <summary><c>GWL_STYLE</c> (<c>WinUser.h</c>): the window's style, for <see cref="GetWindowLongPtr"/>.</summary>
    internal const int GwlStyle = -16;

    /// <summary><c>WS_HSCROLL</c> (<c>WinUser.h</c>): the window shows a horizontal scroll bar.</summary>
    internal const long WsHScroll = 0x00100000;

    /// <summary>
    /// <c>GetCaretPos</c> (<c>WinUser.h</c>): where this thread's caret is, in its window's client
    /// coordinates, as a <c>POINT</c>: x in the low 32 bits of <paramref name="point"/>, y in the high.
    /// </summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCaretPos(out long point);

    /// <summary><c>GetWindowLongPtrW</c> (<c>WinUser.h</c>): one of the window's values, such as <see cref="GwlStyle"/>.</summary>
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetWindowLongPtr(nint window, int index);

    /// <summary>
    /// <c>GetMessagePos</c> (<c>WinUser.h</c>): where the pointer was as the thread's last message came, its x in the
    /// low word and its y in the high one.
    /// </summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetMessagePos();

    /// <summary>
    /// <c>LoadLibraryExW</c> (<c>libloaderapi.h</c>): opens a program or a library, for its resources alone when
    /// <paramref name="flags"/> says so. <paramref name="reserved"/> must be 0.
    /// </summary>
    [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint LoadLibraryEx(string path, nint reserved, uint flags);

    /// <summary><c>FreeLibrary</c> (<c>libloaderapi.h</c>).</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FreeLibrary(nint module);

    /// <summary><c>FindResourceW</c> (<c>WinBase.h</c>): a resource by its number and its kind's; 0 when there is none.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "FindResourceW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint FindResource(nint module, nint name, nint type);

    /// <summary><c>SizeofResource</c> (<c>libloaderapi.h</c>): how many bytes it has.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint SizeofResource(nint module, nint resource);

    /// <summary><c>LoadResource</c> (<c>libloaderapi.h</c>): what <see cref="LockResource"/> takes; it isn't freed.</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint LoadResource(nint module, nint resource);

    /// <summary><c>LockResource</c> (<c>libloaderapi.h</c>): where its bytes are.</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint LockResource(nint resource);
}
