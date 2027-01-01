using WxKit;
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
/// A dialog of Windows' own may take seconds to be ready, the font dialog above all, which looks at every font first, and
/// what it takes from the queue meanwhile may be lost. So the key is pressed again when the dialog has answered since and is
/// still there.
/// </para>
/// <para>
/// The modal loop ends only when the dialog closes, so a dialog that came too late, or that the key
/// didn't close, would keep the test waiting for ever, and end the whole run (<see cref="GuiThreadGuard"/>). When
/// <c>timeout</c> runs out, the closer sends <c>WM_CLOSE</c> to the windows the GUI thread showed since the call, and to
/// those it still shows, until that thread is out of the loop, and gives false, which fails the test alone.
/// </para>
/// </remarks>
internal static class DialogCloser {
    /// <summary>The class of a native dialog's window (<c>WC_DIALOG</c>).</summary>
    public const string DialogClass = "#32770";

    /// <summary><c>WM_CLOSE</c> (<c>WinUser.h</c>): a window is asked to close, as its Close button does.</summary>
    private const int WmClose = 0x0010;

    /// <summary><c>WM_NULL</c> (<c>WinUser.h</c>): does nothing, so an answer to it says that the thread takes messages.</summary>
    private const uint NullMessage = 0x0000;

    /// <summary><c>SMTO_ABORTIFHUNG</c> (<c>WinUser.h</c>): doesn't wait for a thread Windows takes to be hung.</summary>
    private const uint AbortIfHung = 0x0002;

    /// <summary>How long a dialog has to close before the key is pressed, or it's asked to close, again.</summary>
    private static readonly TimeSpan RetryTime = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a dialog that came late, or stayed, is asked to close for: with the 5 seconds tests give a dialog, less than
    /// <see cref="GuiThreadGuard"/> waits.
    /// </summary>
    private static readonly TimeSpan ClosingTime = TimeSpan.FromSeconds(20);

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
            if (dialog != 0) {
                inspect?.Invoke(dialog);
                if (await PressUntilClosed(dialog, key, deadline)) {
                    return true;
                }
            }

            await CloseNew(guiThread, before);
            return false;
        });
    }

    /// <summary>
    /// Asks every dialog <paramref name="guiThread"/> shows that takes input to close, as <see cref="GuiThreadGuard"/> does
    /// with one nobody waits for.
    /// </summary>
    internal static void CloseDialogs(uint guiThread) {
        for (var window = NativeMethods.FindWindowEx(0, 0, DialogClass, null);
            window != 0;
            window = NativeMethods.FindWindowEx(0, window, DialogClass, null)) {
            if (NativeMethods.GetWindowThreadProcessId(window, out _) == guiThread && TakesInput(window)) {
                NativeMethods.PostMessage(window, WmClose, 0, 0);
            }
        }
    }

    /// <summary>Presses <paramref name="key"/> in <paramref name="dialog"/>, once and again, until it closes.</summary>
    /// <returns>Whether it closed by <paramref name="deadline"/>.</returns>
    private static async Task<bool> PressUntilClosed(nint dialog, int key, DateTime deadline) {
        while (true) {
            // A repeat count of 1; the key up also has the previous state and the transition set.
            NativeMethods.PostMessage(dialog, KeyPresser.KeyDown, key, 1);
            NativeMethods.PostMessage(dialog, KeyPresser.KeyUp, key, unchecked((nint)0xC0000001));
            var pressed = DateTime.UtcNow;
            while (true) {
                if (!NativeMethods.IsShown(dialog)) {
                    return true;
                }

                if (DateTime.UtcNow > deadline) {
                    return false;
                }

                await Task.Delay(20);
                // Never while the key may still be in the queue: closed by it, the dialog would get another.
                if (DateTime.UtcNow - pressed > RetryTime && Answers(dialog) && TakesInput(dialog)) {
                    break;
                }
            }
        }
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
                && NativeMethods.IsShown(window)) {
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
    /// <paramref name="before"/> doesn't to close: the modal dialog the test is stuck in, whatever its title. One that isn't
    /// there yet is waited for while the thread is busy with it, for up to <see cref="ClosingTime"/>.
    /// </summary>
    private static async Task CloseNew(uint guiThread, HashSet<nint> before) {
        var until = DateTime.UtcNow + ClosingTime;
        // Runs once the thread takes work: in the dialog's loop, when it's shown by then, or out of it.
        TaskCompletionSource free = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(free.SetResult);
        while (DateTime.UtcNow < until) {
            var isFree = free.Task.IsCompleted;
            var shown = WindowsOf(guiThread).Where(window => !before.Contains(window) && TakesInput(window)).ToList();
            if (isFree && shown.Count == 0) {
                return;
            }

            foreach (var window in shown) {
                NativeMethods.PostMessage(window, WmClose, 0, 0);
            }

            await Task.Delay(shown.Count > 0 ? RetryTime : TimeSpan.FromMilliseconds(20));
        }
    }

    /// <summary>Whether <paramref name="window"/> is shown, and no dialog over it has its input.</summary>
    private static bool TakesInput(nint window) => NativeMethods.IsShown(window) && NativeMethods.IsWindowEnabled(window);

    /// <summary>Whether the thread of <paramref name="window"/> takes messages now.</summary>
    private static bool Answers(nint window) =>
        NativeMethods.SendMessageTimeout(window, NullMessage, 0, 0, AbortIfHung, (uint)RetryTime.TotalMilliseconds, out _) != 0;
}
