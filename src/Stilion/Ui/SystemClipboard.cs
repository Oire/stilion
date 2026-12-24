using Serilog;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Ui;

/// <summary>
/// The clipboard, which only one program can have open at a time: each call tries again for as long as wxWidgets
/// does, about 200 ms, since clipboard history, a clipboard manager or a screen reader may have it for a moment
/// after it changes, and says whether it worked. Every member must be called on the GUI thread.
/// </summary>
internal static class SystemClipboard {
    /// <summary>How many times each call tries.</summary>
    private const int Tries = 11;

    /// <summary>How long it waits between two tries, on the GUI thread.</summary>
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(20);

    private static readonly ILogger Logger = Log.ForContext(typeof(SystemClipboard));

    /// <summary>A number that changes with what the clipboard holds, whichever program changes it.</summary>
    public static uint ChangeNumber => NativeMethods.GetClipboardSequenceNumber();

    /// <summary>
    /// Puts <paramref name="text"/> on the clipboard, where it stays after Stilion exits. Returns false when
    /// another program has the clipboard open, which then holds what it held.
    /// </summary>
    public static bool TrySetText(string text) {
        // WxKit tries for as long itself.
        if (!Clipboard.SetText(text)) {
            Logger.Warning("The clipboard couldn't be opened to copy a text");
            return false;
        }

        // It's on the clipboard either way; without this, only until Stilion exits.
        if (!Clipboard.Flush()) {
            Logger.Warning("The text on the clipboard will go when Stilion exits");
        }

        return true;
    }

    /// <summary>
    /// Reads the clipboard's text for <paramref name="window"/>: null in <paramref name="text"/> when it holds none.
    /// Returns false when another program has the clipboard open, so what it holds can't be known.
    /// </summary>
    public static bool TryGetText(Window window, out string? text) {
        text = null;
        if (!WaitUntilFree(window)) {
            return false;
        }

        text = Clipboard.GetText();
        // Another program can open it just then.
        return text is not null || !Clipboard.HasText;
    }

    /// <summary>
    /// Waits until <paramref name="window"/> can open the clipboard; false when another program still has it open.
    /// </summary>
    public static bool WaitUntilFree(Window window) {
        ArgumentNullException.ThrowIfNull(window);

        // Never for no window: when the other program opened it for none either, Windows lets both in, and closing
        // it would take it from that program.
        var handle = window.NativeHandle;
        return Retry(() => NativeMethods.OpenClipboard(handle) && NativeMethods.CloseClipboard());
    }

    /// <summary>
    /// Has a control copy its selection with <paramref name="copy"/>, which says nothing when it can't. Returns
    /// whether it's on the clipboard.
    /// </summary>
    public static bool TryCopy(Action copy) => Retry(() => {
        var before = ChangeNumber;
        copy();
        // Another program's own change would raise the number, too.
        return ChangeNumber != before && IsOwnedByStilion();
    });

    /// <summary>
    /// Runs <paramref name="attempt"/> until it works, and says whether it did. The last failure is logged: which
    /// program had the clipboard isn't, since Windows seldom knows.
    /// </summary>
    internal static bool Retry(Func<bool> attempt) {
        for (var tries = 1; ; tries++) {
            if (attempt()) {
                return true;
            }

            if (tries == Tries) {
                Logger.Warning("Another program kept the clipboard open");
                return false;
            }

            Thread.Sleep(Wait);
        }
    }

    private static bool IsOwnedByStilion() {
        var owner = NativeMethods.GetClipboardOwner();
        if (owner == 0) {
            return false;
        }

        _ = NativeMethods.GetWindowThreadProcessId(owner, out var process);
        return process == Environment.ProcessId;
    }

    /// <summary>Tells the user in a message box over <paramref name="window"/> that the clipboard is in use.</summary>
    public static void ShowInUse(Window window) => MessageBox.Show(
        FailureMessages.ClipboardInUse,
        App.Name,
        MessageDialogStyle.Ok | MessageDialogStyle.IconError,
        window
    );
}
