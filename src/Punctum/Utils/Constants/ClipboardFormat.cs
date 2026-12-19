namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// The standard clipboard formats, from <c>WinUser.h</c>, that the editor pastes and takes drops in.
/// </summary>
internal static class ClipboardFormat {
    /// <summary><c>CF_TEXT</c> (<c>WinUser.h</c>): text in the ANSI code page, with no formats.</summary>
    public const int Text = 1;

    /// <summary><c>CF_UNICODETEXT</c> (<c>WinUser.h</c>): UTF-16 text, with no formats.</summary>
    public const int UnicodeText = 13;
}
