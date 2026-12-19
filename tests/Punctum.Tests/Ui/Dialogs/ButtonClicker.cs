using WxKit;
using InteropMethods = Oire.Punctum.Interop.NativeMethods;

namespace Oire.Punctum.Tests.Ui.Dialogs;

/// <summary>
/// Tells a dialog what Windows tells it when the user works one of its controls, through
/// <c>WM_COMMAND</c> to the dialog, never real input.
/// </summary>
internal static class ButtonClicker {
    /// <summary>Clicks <paramref name="button"/>, as Windows tells its dialog of a click.</summary>
    public static void Click(Window dialog, Window button) => Notify(dialog, button, notification: 0);

    /// <summary>
    /// Tells <paramref name="dialog"/> that <paramref name="control"/> sent
    /// <paramref name="notification"/>: <c>BN_CLICKED</c> (0) for a click, <c>CBN_SELCHANGE</c> for a
    /// combo box's choice.
    /// </summary>
    public static void Notify(Window dialog, Window control, int notification) =>
        // The id in the low word, the notification in the high word; wxWidgets' own ids are negative.
        InteropMethods.SendMessage(dialog.NativeHandle, Win32Messages.WmCommand, (notification << 16) | (ushort)control.Id, control.NativeHandle);
}
