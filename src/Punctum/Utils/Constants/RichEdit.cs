namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// The Win32 edit and RichEdit messages the coloring code sends to the text control.
/// </summary>
internal static class RichEdit {
    /// <summary><c>WM_USER</c> (<c>WinUser.h</c>): the first message number a window class may define.</summary>
    public const int WmUser = 0x0400;

    /// <summary>
    /// <c>EM_LINESCROLL</c> (<c>WinUser.h</c>): scrolls by <c>wParam</c> characters and
    /// <c>lParam</c> lines.
    /// </summary>
    public const int EmLineScroll = 0x00B6;

    /// <summary><c>EM_GETMODIFY</c> (<c>WinUser.h</c>): nonzero when the text is marked modified.</summary>
    public const int EmGetModify = 0x00B8;

    /// <summary><c>EM_SETMODIFY</c> (<c>WinUser.h</c>): marks the text modified (<c>wParam</c> TRUE) or not.</summary>
    public const int EmSetModify = 0x00B9;

    /// <summary><c>EM_GETFIRSTVISIBLELINE</c> (<c>WinUser.h</c>): the first visible line, from 0.</summary>
    public const int EmGetFirstVisibleLine = 0x00CE;

    /// <summary>
    /// <c>EM_CHARFROMPOS</c> (<c>WinUser.h</c>): the character nearest a point; a RichEdit control
    /// takes a <c>POINTL*</c> in <c>lParam</c>.
    /// </summary>
    public const int EmCharFromPos = 0x00D7;

    /// <summary>
    /// <c>EM_EXLINEFROMCHAR</c> (<c>richedit.h</c>, <c>WM_USER + 54</c>): the line of the character
    /// index in <c>lParam</c>, which may be past 64K.
    /// </summary>
    public const int EmExLineFromChar = WmUser + 54;

    /// <summary>
    /// <c>EM_GETOLEINTERFACE</c> (<c>richedit.h</c>, <c>WM_USER + 60</c>): writes the control's
    /// <c>IRichEditOle*</c>, already AddRef'd, to the pointer in <c>lParam</c>.
    /// </summary>
    public const int EmGetOleInterface = WmUser + 60;
}
