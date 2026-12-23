namespace Oire.Stilion.Utils.Constants;

/// <summary>The edit control style bits Stilion reads, and the indexes a window's styles are read at, from <c>WinUser.h</c>.</summary>
internal static class EditStyle {
    /// <summary><c>GWL_STYLE</c> (<c>WinUser.h</c>): the window's style, for <c>GetWindowLongPtrW</c>.</summary>
    public const int GwlStyle = -16;

    /// <summary><c>GWL_EXSTYLE</c> (<c>WinUser.h</c>): the window's extended style, for <c>GetWindowLongPtrW</c>.</summary>
    public const int GwlExStyle = -20;

    /// <summary><c>WS_EX_RTLREADING</c> (<c>WinUser.h</c>): an extended style, the text read right to left; in a
    /// mirrored window, left to right.</summary>
    public const int WsExRtlReading = 0x2000;

    /// <summary><c>ES_READONLY</c> (<c>WinUser.h</c>): an edit or RichEdit control that takes no typing.</summary>
    public const int EsReadOnly = 0x0800;
}
