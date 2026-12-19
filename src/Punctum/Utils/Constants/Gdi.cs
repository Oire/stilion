namespace Oire.Punctum.Utils.Constants;

/// <summary>The GDI values, from <c>wingdi.h</c>, that the editor finds installed fonts with.</summary>
internal static class Gdi {
    /// <summary>
    /// <c>DEFAULT_CHARSET</c> (<c>wingdi.h</c>): in <c>EnumFontFamiliesExW</c>'s <c>LOGFONTW</c>, a
    /// face in any character set.
    /// </summary>
    public const byte DefaultCharSet = 1;

    /// <summary>
    /// <c>LF_FACESIZE</c> (<c>wingdi.h</c>): how many characters a <c>LOGFONTW</c>'s face name holds,
    /// its terminating null included.
    /// </summary>
    public const int FaceSize = 32;
}
