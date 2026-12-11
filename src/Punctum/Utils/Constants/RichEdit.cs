namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// The Win32 edit and RichEdit messages the coloring code sends to the text control.
/// </summary>
internal static class RichEdit {
    /// <summary><c>WM_USER</c> (<c>WinUser.h</c>): the first message number a window class may define.</summary>
    public const int WmUser = 0x0400;

    /// <summary>
    /// <c>EM_SCROLL</c> (<c>WinUser.h</c>): scrolls vertically as the scroll bar would, by the
    /// <c>SB_*</c> action in <c>wParam</c>, such as <see cref="SbPageDown"/>.
    /// </summary>
    public const int EmScroll = 0x00B5;

    /// <summary><c>EM_GETMODIFY</c> (<c>WinUser.h</c>): nonzero when the text is marked modified.</summary>
    public const int EmGetModify = 0x00B8;

    /// <summary><c>EM_SETMODIFY</c> (<c>WinUser.h</c>): marks the text modified (<c>wParam</c> TRUE) or not.</summary>
    public const int EmSetModify = 0x00B9;

    /// <summary>
    /// <c>EM_GETLINECOUNT</c> (<c>WinUser.h</c>): how many lines the control has; 1 when it's
    /// empty.
    /// </summary>
    public const int EmGetLineCount = 0x00BA;

    /// <summary>
    /// <c>EM_REPLACESEL</c> (<c>WinUser.h</c>): replaces the selection with the text at the pointer
    /// in <c>lParam</c>, undoably when <c>wParam</c> is TRUE.
    /// </summary>
    public const int EmReplaceSel = 0x00C2;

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
    /// <c>EM_GETEVENTMASK</c> (<c>richedit.h</c>, <c>WM_USER + 59</c>): the notifications the
    /// control sends its parent, as <c>ENM_*</c> flags.
    /// </summary>
    public const int EmGetEventMask = WmUser + 59;

    /// <summary>
    /// <c>EM_GETOLEINTERFACE</c> (<c>richedit.h</c>, <c>WM_USER + 60</c>): writes the control's
    /// <c>IRichEditOle*</c>, already AddRef'd, to the pointer in <c>lParam</c>.
    /// </summary>
    public const int EmGetOleInterface = WmUser + 60;

    /// <summary>
    /// <c>EM_PASTESPECIAL</c> (<c>richedit.h</c>, <c>WM_USER + 64</c>): pastes the clipboard's data
    /// in the clipboard format in <c>wParam</c>, such as <see cref="ClipboardFormat.UnicodeText"/>,
    /// undoably; <c>lParam</c> may be 0.
    /// </summary>
    public const int EmPasteSpecial = WmUser + 64;

    /// <summary>
    /// <c>EM_SETEVENTMASK</c> (<c>richedit.h</c>, <c>WM_USER + 69</c>): sets the notifications the
    /// control sends its parent to the <c>ENM_*</c> flags in <c>lParam</c>; returns the old mask.
    /// </summary>
    public const int EmSetEventMask = WmUser + 69;

    /// <summary>
    /// <c>ENM_CHANGE</c> (<c>richedit.h</c>): the event mask flag for <c>EN_CHANGE</c>, which
    /// wxWidgets turns into <c>TextChanged</c>.
    /// </summary>
    public const int EnmChange = 0x00000001;

    /// <summary>
    /// <c>SB_PAGEDOWN</c> (<c>WinUser.h</c>): the <see cref="EmScroll"/> action that scrolls down
    /// by a screen.
    /// </summary>
    public const int SbPageDown = 3;
}
