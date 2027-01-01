namespace Oire.Stilion.Utils.Constants;

/// <summary>
/// The style bits any window may have that Stilion reads or changes, and the indexes a window's styles are read at,
/// from <c>WinUser.h</c>.
/// </summary>
internal static class NativeWindowStyle {
    /// <summary><c>GWL_STYLE</c> (<c>WinUser.h</c>): the window's style, for <c>GetWindowLongPtrW</c>.</summary>
    public const int GwlStyle = -16;

    /// <summary><c>GWL_EXSTYLE</c> (<c>WinUser.h</c>): the window's extended style, for <c>GetWindowLongPtrW</c>.</summary>
    public const int GwlExStyle = -20;

    /// <summary><c>WS_VISIBLE</c> (<c>WinUser.h</c>): a style, the window shown.</summary>
    public const int WsVisible = 0x10000000;

    /// <summary><c>WS_EX_RTLREADING</c> (<c>WinUser.h</c>): an extended style, the text read right to left; in a
    /// mirrored window, left to right.</summary>
    public const int WsExRtlReading = 0x2000;
}
