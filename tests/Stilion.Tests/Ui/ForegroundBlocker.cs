using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Keeps the system from making a test's window the foreground window: every top-level window the
/// GUI thread creates, the tests' frames and the dialogs and message boxes Stilion shows, gets
/// <c>WS_EX_NOACTIVATE</c> as it's created.
/// </summary>
/// <remarks>
/// <para>
/// Tests show their windows without activating them, but the system still hands the foreground to
/// the next window in line when the user closes or minimizes the foreground window, and a test's
/// window shown last is often that one. The user's keys would then reach the test, and the GUI
/// thread's keyboard state would follow the user's keys, which a key a test presses is read with.
/// <c>WS_EX_NOACTIVATE</c> keeps the system from choosing the window; the focus a test gives a
/// window with <c>SetFocus</c> is the GUI thread's own, and works as before.
/// </para>
/// <para>
/// A thread hook (<c>WH_CBT</c>) on the GUI thread alone sets the style on <c>HCBT_CREATEWND</c>,
/// with <c>SetWindowLongPtr</c>, before the window has its first message: the system doesn't take
/// an extended style changed in the hook's <c>CREATESTRUCT</c>. Install it on the GUI thread before
/// the first window is created.
/// </para>
/// </remarks>
internal static unsafe partial class ForegroundBlocker {
    /// <summary><c>WH_CBT</c> (<c>WinUser.h</c>): a hook told before a window is created or activated.</summary>
    private const int CbtHook = 5;

    /// <summary>
    /// <c>HCBT_CREATEWND</c> (<c>WinUser.h</c>): a window is about to be created; the window is in
    /// <c>wParam</c>.
    /// </summary>
    private const int CreatingWindow = 3;

    /// <summary><c>WS_CHILD</c> (<c>WinUser.h</c>): a child window, which is never activated itself.</summary>
    private const uint ChildStyle = 0x40000000;

    /// <summary><c>WS_EX_NOACTIVATE</c> (<c>WinUser.h</c>): the system never makes the window the foreground window.</summary>
    internal const uint NoActivate = 0x08000000;

    /// <summary><c>GWL_EXSTYLE</c> (<c>WinUser.h</c>): the window's extended style, for <see cref="NativeMethods.GetWindowLongPtr"/>.</summary>
    internal const int ExtendedStyleIndex = -20;

    private static nint _hook;

    /// <summary>Whether the hook is installed.</summary>
    public static bool IsInstalled => _hook != 0;

    /// <summary>Installs the hook on the calling thread, the GUI thread; once.</summary>
    /// <exception cref="InvalidOperationException"><c>SetWindowsHookEx</c> failed.</exception>
    public static void Install() {
        if (_hook != 0) {
            return;
        }

        _hook = SetWindowsHookEx(CbtHook, &OnCbt, 0, NativeMethods.GetCurrentThreadId());
        if (_hook == 0) {
            throw new InvalidOperationException($"SetWindowsHookEx failed with error {Marshal.GetLastPInvokeError()}.");
        }
    }

    /// <summary>Whether <paramref name="window"/> has <c>WS_EX_NOACTIVATE</c>.</summary>
    public static bool IsBlocked(nint window) =>
        ((ulong)NativeMethods.GetWindowLongPtr(window, ExtendedStyleIndex) & NoActivate) != 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnCbt(int code, nint wParam, nint lParam) {
        if (code == CreatingWindow) {
            // The window is there, with the styles it was created with, before its first message.
            if (((ulong)NativeMethods.GetWindowLongPtr(wParam, NativeMethods.GwlStyle) & ChildStyle) == 0) {
                var extendedStyle = NativeMethods.GetWindowLongPtr(wParam, ExtendedStyleIndex);
                SetWindowLongPtr(wParam, ExtendedStyleIndex, extendedStyle | (nint)NoActivate);
            }
        }

        return CallNextHookEx(0, code, wParam, lParam);
    }

    /// <summary><c>SetWindowsHookExW</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SetWindowsHookEx(
        int hookType,
        delegate* unmanaged[Stdcall]<int, nint, nint, nint> procedure,
        nint module,
        uint threadId
    );

    /// <summary><c>SetWindowLongPtrW</c> (<c>WinUser.h</c>): sets one of the window's values.</summary>
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    /// <summary><c>CallNextHookEx</c> (<c>WinUser.h</c>).</summary>
    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
}
