using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Presses a key in the next native dialog this process shows, titled Stilion, such as a message
/// box or a task dialog, from a thread of its own while the GUI thread waits in the dialog's modal
/// loop: the loop takes the key as the keyboard's, so Escape closes the dialog as the user's would.
/// </summary>
/// <remarks>
/// <para>
/// Call it on the GUI thread, just before the call that shows the dialog. Only a window that comes
/// after the call counts: a dialog an earlier test destroyed can still be on screen, since
/// wxWidgets hides a destroyed top-level window at once only while another one is shown, and
/// deletes it at the next idle time, which may come after the next test has started.
/// </para>
/// <para>
/// The modal loop ends only when the dialog closes, so a dialog that never came, or that the key
/// didn't close, would keep the test waiting for ever. When <c>timeout</c> runs out, the closer
/// sends <c>WM_CLOSE</c> to the windows the GUI thread showed since the call, which ends the loop,
/// and gives false, which fails the test.
/// </para>
/// </remarks>
internal static class DialogCloser {
    /// <summary>The class of a native dialog's window (<c>WC_DIALOG</c>).</summary>
    public const string DialogClass = "#32770";

    /// <summary><c>WM_CLOSE</c> (<c>WinUser.h</c>): a window is asked to close, as its Close button does.</summary>
    private const int WmClose = 0x0010;

    /// <summary>
    /// Waits, off the GUI thread, for a new visible dialog of this process titled Stilion, posts it
    /// <paramref name="key"/>'s key down and key up, and waits for it to close.
    /// </summary>
    /// <returns>Whether a dialog came within <paramref name="timeout"/>, got the key, and closed.</returns>
    public static Task<bool> PressWhenShown(int key, TimeSpan timeout) => PressWhenShown(key, timeout, App.Name, DialogClass);

    /// <summary>
    /// Waits, off the GUI thread, for a new visible window of this process titled
    /// <paramref name="title"/>, of the class <paramref name="className"/> (any class when null),
    /// such as one of wxWidgets' own dialogs, posts it <paramref name="key"/>'s key down and key up,
    /// and waits for it to close. <paramref name="inspect"/>, when given, gets the window first, off the GUI thread.
    /// </summary>
    /// <returns>Whether a window came within <paramref name="timeout"/>, got the key, and closed.</returns>
    public static Task<bool> PressWhenShown(
        int key,
        TimeSpan timeout,
        string title,
        string? className,
        Action<nint>? inspect = null
    ) {
        var deadline = DateTime.UtcNow + timeout;
        var guiThread = NativeMethods.GetCurrentThreadId();
        // Read now, on the GUI thread, before the dialog can exist.
        HashSet<nint> before = [.. WindowsOf(guiThread)];
        return Task.Run(async () => {
            var dialog = await WaitFor(() => FindNew(guiThread, before, title, className), deadline);
            if (dialog == 0) {
                CloseNew(guiThread, before);
                return false;
            }

            inspect?.Invoke(dialog);
            // A repeat count of 1; the key up also has the previous state and the transition set.
            NativeMethods.PostMessage(dialog, KeyPresser.KeyDown, key, 1);
            NativeMethods.PostMessage(dialog, KeyPresser.KeyUp, key, unchecked((nint)0xC0000001));
            var closed = await WaitFor(() => NativeMethods.IsWindowVisible(dialog) ? 0 : dialog, deadline);
            if (closed == 0) {
                CloseNew(guiThread, before);
                return false;
            }

            return true;
        });
    }

    /// <summary>Asks <paramref name="find"/> every 20 ms until it gives a window, or 0 once <paramref name="deadline"/> passes.</summary>
    private static async Task<nint> WaitFor(Func<nint> find, DateTime deadline) {
        while (true) {
            if (find() is var window and not 0) {
                return window;
            }

            if (DateTime.UtcNow > deadline) {
                return 0;
            }

            await Task.Delay(20);
        }
    }

    /// <summary>
    /// A visible top-level window of <paramref name="guiThread"/>, not in <paramref name="before"/>,
    /// titled <paramref name="title"/> and of the class <paramref name="className"/> (any when null), or 0.
    /// </summary>
    private static nint FindNew(uint guiThread, HashSet<nint> before, string title, string? className) {
        for (var window = NativeMethods.FindWindowEx(0, 0, className, title);
            window != 0;
            window = NativeMethods.FindWindowEx(0, window, className, title)) {
            if (!before.Contains(window)
                && NativeMethods.GetWindowThreadProcessId(window, out _) == guiThread
                && NativeMethods.IsWindowVisible(window)) {
                return window;
            }
        }

        return 0;
    }

    /// <summary>Every top-level window <paramref name="guiThread"/> has, shown or hidden.</summary>
    private static IEnumerable<nint> WindowsOf(uint guiThread) {
        for (var window = NativeMethods.FindWindowEx(0, 0, null, null);
            window != 0;
            window = NativeMethods.FindWindowEx(0, window, null, null)) {
            if (NativeMethods.GetWindowThreadProcessId(window, out _) == guiThread) {
                yield return window;
            }
        }
    }

    /// <summary>
    /// Asks every visible, enabled top-level window <paramref name="guiThread"/> has and
    /// <paramref name="before"/> doesn't to close: the modal dialog the test is stuck in, whatever its title.
    /// </summary>
    private static void CloseNew(uint guiThread, HashSet<nint> before) {
        foreach (var window in WindowsOf(guiThread)) {
            if (!before.Contains(window) && NativeMethods.IsWindowVisible(window) && NativeMethods.IsWindowEnabled(window)) {
                NativeMethods.PostMessage(window, WmClose, 0, 0);
            }
        }
    }
}
