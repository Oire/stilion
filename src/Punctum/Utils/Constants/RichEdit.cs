namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// The Win32 edit and RichEdit messages Punctum sends to the editor's text control.
/// </summary>
internal static class RichEdit {
    /// <summary><c>WM_USER</c> (<c>WinUser.h</c>): the first message number a window class may define.</summary>
    public const int WmUser = 0x0400;

    /// <summary>
    /// <c>EM_SCROLL</c> (<c>WinUser.h</c>): scrolls vertically as the scroll bar would, by the
    /// <c>SB_*</c> action in <c>wParam</c>, such as <see cref="SbPageDown"/>.
    /// </summary>
    public const int EmScroll = 0x00B5;

    /// <summary>
    /// <c>EM_LINESCROLL</c> (<c>WinUser.h</c>): scrolls by the characters in <c>wParam</c> sideways
    /// and the lines in <c>lParam</c> down (up when negative).
    /// </summary>
    public const int EmLineScroll = 0x00B6;

    /// <summary>
    /// <c>EM_GETSEL</c> (<c>WinUser.h</c>): writes the selection's start and end, as character
    /// positions, to the pointers in <c>wParam</c> and <c>lParam</c>.
    /// </summary>
    public const int EmGetSel = 0x00B0;

    /// <summary>
    /// <c>EM_GETRECT</c> (<c>WinUser.h</c>): writes the formatting rectangle, where the text is
    /// laid out, in client coordinates, to the <c>RECT*</c> in <c>lParam</c>.
    /// </summary>
    public const int EmGetRect = 0x00B2;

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
    /// <c>EM_LINEINDEX</c> (<c>WinUser.h</c>): the character index of the start of the line in
    /// <c>wParam</c>; -1 for a line the control doesn't have, or, in RichEdit, hasn't laid out yet.
    /// </summary>
    public const int EmLineIndex = 0x00BB;

    /// <summary>
    /// <c>EM_REPLACESEL</c> (<c>WinUser.h</c>): replaces the selection with the text at the pointer
    /// in <c>lParam</c>, undoably when <c>wParam</c> is TRUE.
    /// </summary>
    public const int EmReplaceSel = 0x00C2;

    /// <summary><c>EM_GETFIRSTVISIBLELINE</c> (<c>WinUser.h</c>): the first visible line, from 0.</summary>
    public const int EmGetFirstVisibleLine = 0x00CE;

    /// <summary>
    /// <c>EM_POSFROMCHAR</c> (<c>WinUser.h</c>): a RichEdit control writes where the character at
    /// the index in <c>lParam</c> is drawn, in client coordinates, to the <c>POINTL*</c> in
    /// <c>wParam</c>.
    /// </summary>
    public const int EmPosFromChar = 0x00D6;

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
    /// <c>EM_SETEVENTMASK</c> (<c>richedit.h</c>, <c>WM_USER + 69</c>): sets the notifications the
    /// control sends its parent to the <c>ENM_*</c> flags in <c>lParam</c>; returns the old mask.
    /// </summary>
    public const int EmSetEventMask = WmUser + 69;

    /// <summary>
    /// <c>EM_SETOLECALLBACK</c> (<c>richedit.h</c>, <c>WM_USER + 70</c>): gives the control the
    /// <c>IRichEditOleCallback*</c> in <c>lParam</c>, which it keeps a reference to, in place of the one
    /// it had; returns nonzero when it took it.
    /// </summary>
    public const int EmSetOleCallback = WmUser + 70;

    /// <summary>
    /// <c>EM_SETTARGETDEVICE</c> (<c>richedit.h</c>, <c>WM_USER + 72</c>): with no device in
    /// <c>wParam</c>, wraps lines to the window when <c>lParam</c> is 0, and doesn't wrap them when
    /// it is 1.
    /// </summary>
    public const int EmSetTargetDevice = WmUser + 72;

    /// <summary>
    /// <c>EM_GETTEXTRANGE</c> (<c>richedit.h</c>, <c>WM_USER + 75</c>): copies the characters of the
    /// range in the <c>TEXTRANGEW*</c> in <c>lParam</c> to its buffer, with a terminating null, a
    /// paragraph's break as <c>\r</c>; returns how many it copied, the null left out.
    /// </summary>
    public const int EmGetTextRange = WmUser + 75;

    /// <summary>
    /// <c>EM_SHOWSCROLLBAR</c> (<c>richedit.h</c>, <c>WM_USER + 96</c>): shows (<c>lParam</c> TRUE)
    /// or hides the scroll bar in <c>wParam</c>, such as <see cref="SbHorz"/>.
    /// </summary>
    public const int EmShowScrollBar = WmUser + 96;

    /// <summary>
    /// <c>EM_GETSCROLLPOS</c> (<c>richedit.h</c>, <c>WM_USER + 221</c>): writes how far the view is
    /// scrolled, in pixels, to the <c>POINT*</c> in <c>lParam</c>.
    /// </summary>
    public const int EmGetScrollPos = WmUser + 221;

    /// <summary>
    /// <c>EM_SETSCROLLPOS</c> (<c>richedit.h</c>, <c>WM_USER + 222</c>): scrolls the view to the
    /// point, in pixels, at the <c>POINT*</c> in <c>lParam</c>. The selection stays as it is.
    /// </summary>
    public const int EmSetScrollPos = WmUser + 222;

    /// <summary><c>IID_IRichEditOleCallback</c> (<c>richole.h</c>).</summary>
    public const string IidRichEditOleCallback = "00020D03-0000-0000-C000-000000000046";

    /// <summary>
    /// <c>RECO_PASTE</c> (<c>richole.h</c>): the data <c>IRichEditOleCallback::QueryAcceptData</c>
    /// is asked about is pasted from the clipboard.
    /// </summary>
    public const int RecoPaste = 0;

    /// <summary>
    /// <c>RECO_DROP</c> (<c>richole.h</c>): the data <c>IRichEditOleCallback::QueryAcceptData</c>
    /// is asked about is dragged in and dropped.
    /// </summary>
    public const int RecoDrop = 1;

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

    /// <summary><c>SB_HORZ</c> (<c>WinUser.h</c>): the horizontal scroll bar, for <see cref="EmShowScrollBar"/>.</summary>
    public const int SbHorz = 0;
}
