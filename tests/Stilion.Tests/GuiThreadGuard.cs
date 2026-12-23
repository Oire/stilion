using System.Runtime.InteropServices;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils.Constants;
using AppNativeMethods = Oire.Stilion.Ui.NativeMethods;

namespace Oire.Stilion.Tests;

/// <summary>
/// Ends the wait for work given to the GUI thread when that thread stops taking any: the time limits of
/// <see cref="Gui.Run(Action)"/> and <see cref="Gui.WaitUntil(Func{Boolean})"/> go on in that thread too, so none of
/// them ends while it waits in a loop that isn't wxWidgets', such as a menu's or a message box's.
/// </summary>
/// <remarks>
/// Seen on 2026-12-23: a dialog wxWidgets showed by itself kept the thread, with nothing of the tests' or Stilion's on
/// its stack, until the whole run was stopped. <see cref="WxErrorCollector"/> prevents that one; for another, what fails
/// says how the thread was found.
/// </remarks>
internal static class GuiThreadGuard {
    /// <summary>
    /// How long the thread may take: more than a body that ran out of time takes to fail, twice <see cref="Gui.Timeout"/>.
    /// </summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>How long the thread has to go on once it was sent a message.</summary>
    private static readonly TimeSpan RecoveryTime = TimeSpan.FromSeconds(10);

    /// <summary><c>WM_NULL</c> (<c>WinUser.h</c>): does nothing, but wakes the thread that waits for a message.</summary>
    private const int NullMessage = 0x0000;

    /// <summary><c>WM_CANCELMODE</c> (<c>WinUser.h</c>): the default window procedure ends the window's menu or its moving.</summary>
    private const int CancelMode = 0x001F;

    /// <summary>
    /// Waits, off the GUI thread, for <paramref name="work"/>, which that thread does. When it doesn't end in time, wakes
    /// the thread and fails, whether or not that helped; when it didn't, the whole run ends, since no other test could
    /// go on.
    /// </summary>
    /// <exception cref="TimeoutException">The GUI thread had stopped taking work, and went on once it was sent a message.</exception>
    public static Task<T> Watch<T>(Task<T> work) => Watch(work, Limit);

    /// <summary><see cref="Watch{T}(Task{T})"/> with another limit, for its own test.</summary>
    internal static async Task<T> Watch<T>(Task<T> work, TimeSpan limit) {
        ArgumentNullException.ThrowIfNull(work);

        if (await EndsWithin(work, limit)) {
            return await work;
        }

        var found = $"The GUI thread took no work for {limit.TotalSeconds} seconds. {Describe()}";
        Wake();
        if (await EndsWithin(work, RecoveryTime)) {
            _ = work.Exception;
            throw new TimeoutException($"{found} It went on once it was sent a message.");
        }

        Console.WriteLine($"{found} Sending it a message didn't help, so the run ends here.");
        Environment.Exit(1);
        throw new TimeoutException(found);
    }

    /// <summary>Whether <paramref name="work"/> ends, well or not, within <paramref name="time"/>.</summary>
    private static async Task<bool> EndsWithin(Task work, TimeSpan time) {
        await work.WaitAsync(time).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return work.IsCompleted;
    }

    /// <summary>Has the GUI thread look at its messages again, and leave the menu it waits in, if any.</summary>
    private static void Wake() {
        if (Read() is { MenuOwner: not 0 } info) {
            Ui.NativeMethods.PostMessage(info.MenuOwner, CancelMode, 0, 0);
        }

        Ui.NativeMethods.PostThreadMessage(Gui.ThreadId, NullMessage, 0, 0);
    }

    /// <summary>What the GUI thread waits in, as far as Windows tells other threads.</summary>
    private static string Describe() => (Read() is { } info
        ? $"In a menu: {(info.Flags & (GuiThread.InMenuMode | GuiThread.InPopupMenuMode)) != 0}; flags 0x{info.Flags:X}; "
            + $"menu owner 0x{info.MenuOwner:X}, moved or resized 0x{info.MoveSize:X}, capture 0x{info.Capture:X}, "
            + $"focus 0x{info.Focus:X}."
        : $"Its state couldn't be read (error {Marshal.GetLastPInvokeError()}).")
        + $" Windows shown: {String.Join(", ", ShownWindows())}.";

    /// <summary>The titles of the thread's top-level windows that are shown, such as a dialog's nobody expected.</summary>
    private static IEnumerable<string> ShownWindows() {
        for (var window = Ui.NativeMethods.FindWindowEx(0, 0, null, null);
            window != 0;
            window = Ui.NativeMethods.FindWindowEx(0, window, null, null)) {
            if (Ui.NativeMethods.GetWindowThreadProcessId(window, out _) == Gui.ThreadId && Ui.NativeMethods.IsShown(window)) {
                var title = new char[256];
                yield return $"\"{new string(title, 0, Ui.NativeMethods.InternalGetWindowText(window, title, title.Length))}\"";
            }
        }
    }

    private static GuiThreadInfo? Read() {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return AppNativeMethods.GetGUIThreadInfo(Gui.ThreadId, ref info) ? info : null;
    }
}
