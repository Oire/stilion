namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// Window messages, from <c>WinUser.h</c>, that the editor's text control is answered or watched
/// for, rather than sent.
/// </summary>
internal static class WindowMessage {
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
}
