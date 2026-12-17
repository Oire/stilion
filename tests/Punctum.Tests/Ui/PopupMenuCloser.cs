using Oire.Punctum.Tests.Accessibility;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// Reads the next popup menu this process shows, such as a context menu, through MSAA, and presses
/// a key in it, from a thread of its own while the GUI thread waits in the menu's modal loop: the
/// loop takes the key as the keyboard's, so Escape closes the menu, and an item's mnemonic chooses it,
/// as the user's would.
/// </summary>
internal static class PopupMenuCloser {
    /// <summary>The class of a menu's window (<c>#32768</c>, the system's menu class).</summary>
    private const string MenuClass = "#32768";

    /// <summary>
    /// Waits, off the GUI thread, for a visible menu window of this process, reads its menu through
    /// MSAA, and posts it <paramref name="key"/>'s key down and key up.
    /// </summary>
    /// <returns>
    /// The menu's role and its items, or null when no menu came within <paramref name="timeout"/>.
    /// </returns>
    public static Task<(int Role, IReadOnlyList<MsaaMenuItem> Items)?> ReadAndPressWhenShown(int key, TimeSpan timeout) =>
        Task.Run(async () => {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline) {
                if (FindMenuWindow() is var menu and not 0) {
                    (int Role, IReadOnlyList<MsaaMenuItem> Items)? read = null;
                    try {
                        read = MsaaReader.ReadMenuItems(menu);
                    } finally {
                        // A repeat count of 1; the key up also has the previous state and the transition set.
                        NativeMethods.PostMessage(menu, KeyPresser.KeyDown, key, 1);
                        NativeMethods.PostMessage(menu, KeyPresser.KeyUp, key, unchecked((nint)0xC0000001));
                    }

                    return read;
                }

                await Task.Delay(20);
            }

            return ((int, IReadOnlyList<MsaaMenuItem>)?)null;
        });

    /// <summary>A visible menu window of this process, or 0 when there is none.</summary>
    private static nint FindMenuWindow() {
        var processId = (uint)Environment.ProcessId;
        for (var window = NativeMethods.FindWindowEx(0, 0, MenuClass, null);
            window != 0;
            window = NativeMethods.FindWindowEx(0, window, MenuClass, null)) {
            NativeMethods.GetWindowThreadProcessId(window, out var owner);
            if (owner == processId && NativeMethods.IsWindowVisible(window)) {
                return window;
            }
        }

        return 0;
    }
}
