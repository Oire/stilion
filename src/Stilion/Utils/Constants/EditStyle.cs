namespace Oire.Stilion.Utils.Constants;

/// <summary>
/// The edit control style bits Stilion reads, from <c>WinUser.h</c>, in the style at <see cref="NativeWindowStyle.GwlStyle"/>.
/// </summary>
internal static class EditStyle {
    /// <summary><c>ES_READONLY</c> (<c>WinUser.h</c>): an edit or RichEdit control that takes no typing.</summary>
    public const int EsReadOnly = 0x0800;
}
