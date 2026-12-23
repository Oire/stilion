namespace Oire.Stilion.Tests;

/// <summary>
/// The Win32 messages several tests send to their own windows, which the app itself doesn't send
/// (those are in <c>Utils/Constants</c>); a message one test alone sends stays in that test.
/// </summary>
internal static class Win32Messages {
    /// <summary>
    /// <c>WM_COMMAND</c> (<c>WinUser.h</c>): a control's notification, such as a button's click, the
    /// control's id in the low word of <c>wParam</c> and its window in <c>lParam</c>; or a menu's or an
    /// accelerator's command.
    /// </summary>
    public const int WmCommand = 0x0111;

    /// <summary><c>WM_INITMENUPOPUP</c> (<c>WinUser.h</c>): a menu is about to open.</summary>
    public const int WmInitMenuPopup = 0x0117;

    /// <summary><c>WM_UNINITMENUPOPUP</c> (<c>WinUser.h</c>): a menu has closed.</summary>
    public const int WmUninitMenuPopup = 0x0125;

    /// <summary><c>EM_SETSEL</c> (<c>WinUser.h</c>): selects a range of an edit control's text.</summary>
    public const int EmSetSel = 0x00B1;

    /// <summary>
    /// <c>EM_GETLIMITTEXT</c> (<c>WinUser.h</c>; <c>richedit.h</c>'s <c>WM_USER + 37</c> is used only
    /// where <c>WinUser.h</c>'s isn't): how much text an edit control takes.
    /// </summary>
    public const int EmGetLimitText = 0x00D5;
}
