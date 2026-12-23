namespace Oire.Stilion.Utils.Constants;

/// <summary>The edit control style bits Stilion reads, and the index a window's style is read at, from <c>WinUser.h</c>.</summary>
internal static class EditStyle {
    /// <summary><c>GWL_STYLE</c> (<c>WinUser.h</c>): the window's style, for <c>GetWindowLongPtrW</c>.</summary>
    public const int GwlStyle = -16;

    /// <summary><c>ES_READONLY</c> (<c>WinUser.h</c>): an edit or RichEdit control that takes no typing.</summary>
    public const int EsReadOnly = 0x0800;
}
