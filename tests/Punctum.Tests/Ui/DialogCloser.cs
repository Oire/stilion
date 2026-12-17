using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// Presses a key in the next native dialog this process shows, titled Punctum, such as a message
/// box or a task dialog, from a thread of its own while the GUI thread waits in the dialog's modal
/// loop: the loop takes the key as the keyboard's, so Escape closes the dialog as the user's would.
/// </summary>
internal static class DialogCloser {
    /// <summary>The class of a native dialog's window (<c>WC_DIALOG</c>).</summary>
    private const string DialogClass = "#32770";

    /// <summary>
    /// Waits, off the GUI thread, for a visible dialog of this process titled Punctum, and posts it
    /// <paramref name="key"/>'s key down and key up.
    /// </summary>
    /// <returns>Whether a dialog came within <paramref name="timeout"/> and got the key.</returns>
    public static Task<bool> PressWhenShown(int key, TimeSpan timeout) => PressWhenShown(key, timeout, App.Name, DialogClass);

    /// <summary>
    /// Waits, off the GUI thread, for a visible window of this process titled <paramref name="title"/>,
    /// of the class <paramref name="className"/> (any class when null), such as one of wxWidgets' own
    /// dialogs, and posts it <paramref name="key"/>'s key down and key up.
    /// </summary>
    /// <returns>Whether a window came within <paramref name="timeout"/> and got the key.</returns>
    public static Task<bool> PressWhenShown(int key, TimeSpan timeout, string title, string? className) => Task.Run(async () => {
        var deadline = DateTime.UtcNow + timeout;
        var processId = (uint)Environment.ProcessId;
        while (DateTime.UtcNow < deadline) {
            nint dialog = 0;
            for (nint window = NativeMethods.FindWindowEx(0, 0, className, title);
                window != 0;
                window = NativeMethods.FindWindowEx(0, window, className, title)) {
                NativeMethods.GetWindowThreadProcessId(window, out var owner);
                if (owner == processId && NativeMethods.IsWindowVisible(window)) {
                    dialog = window;
                    break;
                }
            }

            if (dialog != 0) {
                // A repeat count of 1; the key up also has the previous state and the transition set.
                NativeMethods.PostMessage(dialog, KeyPresser.KeyDown, key, 1);
                NativeMethods.PostMessage(dialog, KeyPresser.KeyUp, key, unchecked((nint)0xC0000001));
                return true;
            }

            await Task.Delay(20);
        }

        return false;
    });
}
