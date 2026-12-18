using System.Runtime.InteropServices;
using Oire.Punctum.Tests.Accessibility;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// Reads the next popup menu the GUI thread shows, such as a context menu, through MSAA, and presses
/// a key in it, from a thread of its own while the GUI thread waits in the menu's modal loop: the
/// loop takes the key as the keyboard's, so Escape closes the menu, and an item's mnemonic chooses it,
/// as the user's would.
/// </summary>
/// <remarks>
/// <para>
/// The menu's loop ends only when the menu closes, and the GUI thread waits in it, so a key that
/// didn't close the menu would keep every test after waiting for ever. The closer waits for the
/// GUI thread to be in a popup menu's loop (<c>GetGUIThreadInfo</c>, <c>GUI_POPUPMENUMODE</c>)
/// before it looks for the menu's window, so it never takes a menu window an earlier menu left; it
/// presses the key once, and waits, with a bound, for the loop to end. When it doesn't, the closer
/// posts <c>WM_CANCELMODE</c> to the menu's owner, whose default handling ends the menu as
/// <c>EndMenu</c> does on the GUI thread, and the task fails, so the test fails rather than hangs.
/// </para>
/// <para>
/// It may be started on any thread: the GUI thread's ID is the harness's (<see cref="Gui.ThreadId"/>).
/// </para>
/// </remarks>
internal static partial class PopupMenuCloser {
    /// <summary>The class of a menu's window (<c>#32768</c>, the system's menu class).</summary>
    private const string MenuClass = "#32768";

    /// <summary><c>GUI_INMENUMODE</c> (<c>WinUser.h</c>): the thread is in a menu's loop.</summary>
    private const uint InMenuMode = 0x4;

    /// <summary><c>GUI_POPUPMENUMODE</c> (<c>WinUser.h</c>): the thread's menu loop is a popup menu's.</summary>
    private const uint InPopupMenuMode = 0x10;

    /// <summary><c>WM_CANCELMODE</c> (<c>WinUser.h</c>): the default window procedure ends the window's menu.</summary>
    private const int CancelMode = 0x001F;

    /// <summary>How long a menu has to close once its owner is told to end it.</summary>
    private static readonly TimeSpan EndingTime = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Waits, off the GUI thread, for the GUI thread to show a popup menu, reads its menu through
    /// MSAA, posts it <paramref name="key"/>'s key down and key up, and waits for the menu to close.
    /// </summary>
    /// <returns>
    /// The menu's role and its items, or null when no menu came within <paramref name="timeout"/>.
    /// </returns>
    /// <exception cref="TimeoutException">
    /// The menu didn't close within <paramref name="timeout"/> of the key; the closer ended it.
    /// </exception>
    public static Task<(int Role, IReadOnlyList<MsaaMenuItem> Items)?> ReadAndPressWhenShown(int key, TimeSpan timeout) {
        var guiThread = Gui.ThreadId;
        return Task.Run(async () => {
            var menu = await WaitFor(() => IsInPopupMenu(guiThread) ? FindMenuWindow(guiThread) : 0, timeout);
            if (menu == 0) {
                return ((int, IReadOnlyList<MsaaMenuItem>)?)null;
            }

            (int Role, IReadOnlyList<MsaaMenuItem> Items)? read = null;
            try {
                read = MsaaReader.ReadMenuItems(menu);
            } finally {
                // A repeat count of 1; the key up also has the previous state and the transition set.
                NativeMethods.PostMessage(menu, KeyPresser.KeyDown, key, 1);
                NativeMethods.PostMessage(menu, KeyPresser.KeyUp, key, unchecked((nint)0xC0000001));
                if (await WaitFor(() => IsInMenu(guiThread) ? 0 : 1, timeout) == 0) {
                    var ended = await EndMenu(guiThread);
                    throw new TimeoutException(
                        $"The menu stayed open {timeout.TotalSeconds} seconds after the key 0x{key:X2}; "
                        + (ended ? "it was ended with WM_CANCELMODE." : "WM_CANCELMODE didn't end it either.")
                    );
                }
            }

            return read;
        });
    }

    /// <summary>
    /// Ends the menu <paramref name="guiThread"/> waits in: posts <c>WM_CANCELMODE</c> to its owner,
    /// and waits for the loop to end.
    /// </summary>
    /// <returns>Whether the loop ended within <see cref="EndingTime"/>.</returns>
    private static async Task<bool> EndMenu(uint guiThread) {
        if (ReadThreadInfo(guiThread) is { MenuOwner: not 0 } info) {
            NativeMethods.PostMessage(info.MenuOwner, CancelMode, 0, 0);
        }

        return await WaitFor(() => IsInMenu(guiThread) ? 0 : 1, EndingTime) != 0;
    }

    /// <summary>Asks <paramref name="find"/> every 20 ms until it gives a nonzero value, or 0 once <paramref name="timeout"/> passes.</summary>
    private static async Task<nint> WaitFor(Func<nint> find, TimeSpan timeout) {
        var deadline = DateTime.UtcNow + timeout;
        while (true) {
            if (find() is var found and not 0) {
                return found;
            }

            if (DateTime.UtcNow > deadline) {
                return 0;
            }

            await Task.Delay(20);
        }
    }

    /// <summary>Whether <paramref name="guiThread"/> is in a popup menu's loop.</summary>
    private static bool IsInPopupMenu(uint guiThread) =>
        ReadThreadInfo(guiThread) is { } info && (info.Flags & InPopupMenuMode) != 0;

    /// <summary>Whether <paramref name="guiThread"/> is in a menu's loop, a popup menu's or the menu bar's.</summary>
    private static bool IsInMenu(uint guiThread) =>
        ReadThreadInfo(guiThread) is { } info && (info.Flags & (InMenuMode | InPopupMenuMode)) != 0;

    /// <summary><paramref name="guiThread"/>'s <c>GUITHREADINFO</c>, or null when it can't be read.</summary>
    private static GuiThreadInfo? ReadThreadInfo(uint guiThread) {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(guiThread, ref info) ? info : null;
    }

    /// <summary>A visible menu window of <paramref name="guiThread"/>, or 0 when there is none.</summary>
    private static nint FindMenuWindow(uint guiThread) {
        for (var window = NativeMethods.FindWindowEx(0, 0, MenuClass, null);
            window != 0;
            window = NativeMethods.FindWindowEx(0, window, MenuClass, null)) {
            if (NativeMethods.GetWindowThreadProcessId(window, out _) == guiThread && NativeMethods.IsWindowVisible(window)) {
                return window;
            }
        }

        return 0;
    }

    /// <summary><c>GetGUIThreadInfo</c> (<c>WinUser.h</c>): a thread's active, focus and menu windows, and its modes.</summary>
    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);
}
