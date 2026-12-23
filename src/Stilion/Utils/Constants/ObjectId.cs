namespace Oire.Stilion.Utils.Constants;

/// <summary>
/// The object IDs an accessibility client asks a window for with
/// <see cref="WindowMessage.WmGetObject"/>.
/// </summary>
internal static class ObjectId {
    /// <summary>
    /// <c>OBJID_CLIENT</c> (<c>WinUser.h</c>, <c>0xFFFFFFFC</c>): the window's client area, the
    /// MSAA <c>IAccessible</c> screen readers read an edit control through.
    /// </summary>
    public const int Client = -4;

    /// <summary><c>OBJID_CARET</c> (<c>WinUser.h</c>, <c>0xFFFFFFF8</c>): the caret.</summary>
    public const int Caret = -8;

    /// <summary>
    /// <c>UiaRootObjectId</c> (<c>UIAutomationCoreApi.h</c>): UI Automation asks for the window's
    /// own UI Automation provider. A window that answers 0 has none, and UI Automation reads it
    /// through a proxy of its own instead; for RichEdit, UI Automation's own RichEdit proxy
    /// (UIAutomationCore).
    /// </summary>
    public const int UiaRoot = -25;
}
