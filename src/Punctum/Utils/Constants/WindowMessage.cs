namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// Window messages, from <c>WinUser.h</c>, that the editor's text control and the main windows are
/// sent, answered or watched for. The edit and RichEdit messages are in <see cref="RichEdit"/>.
/// </summary>
internal static class WindowMessage {
    /// <summary>
    /// <c>WM_QUERYENDSESSION</c> (<c>WinUser.h</c>): Windows asks each top-level window whether the
    /// session may end, as the user signs out, restarts or shuts down.
    /// </summary>
    public const int WmQueryEndSession = 0x0011;

    /// <summary>
    /// <c>WM_ENDSESSION</c> (<c>WinUser.h</c>): Windows tells each top-level window whether the session
    /// ends, <c>wParam</c> true when it does; the process may end as soon as the message is handled.
    /// </summary>
    public const int WmEndSession = 0x0016;

    /// <summary>
    /// <c>WM_GETOBJECT</c> (<c>WinUser.h</c>): an accessibility client asks for an object of the
    /// window; <c>lParam</c>, read as a 32-bit value, says which, such as
    /// <see cref="ObjectId.Client"/> for MSAA or <see cref="ObjectId.UiaRoot"/> for UI Automation.
    /// </summary>
    public const int WmGetObject = 0x003D;

    /// <summary>
    /// <c>WM_NCDESTROY</c> (<c>WinUser.h</c>): the last message a window gets before it's
    /// destroyed, where a window subclass removes itself.
    /// </summary>
    public const int WmNcDestroy = 0x0082;

    /// <summary>
    /// <c>WM_KEYDOWN</c> (<c>WinUser.h</c>): a key pressed, with its virtual-key code in
    /// <c>wParam</c>.
    /// </summary>
    public const int WmKeyDown = 0x0100;

    /// <summary>
    /// <c>WM_CHAR</c> (<c>WinUser.h</c>): a character typed, as <c>TranslateMessage</c> posts it
    /// after a key press, with the character in <c>wParam</c> and the repeat count in the low word
    /// of <c>lParam</c>.
    /// </summary>
    public const int WmChar = 0x0102;
}
