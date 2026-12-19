using System.Runtime.InteropServices;
using Oire.Punctum.Utils.Constants;

namespace Oire.Punctum.Ui;

/// <summary>
/// <c>LOGFONTW</c> (<c>wingdi.h</c>): a font's attributes, here what <c>EnumFontFamiliesExW</c> looks
/// for, a face name in any character set.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct LogFontW {
    /// <summary><c>lfHeight</c>.</summary>
    public int Height;

    /// <summary><c>lfWidth</c>.</summary>
    public int Width;

    /// <summary><c>lfEscapement</c>.</summary>
    public int Escapement;

    /// <summary><c>lfOrientation</c>.</summary>
    public int Orientation;

    /// <summary><c>lfWeight</c>.</summary>
    public int Weight;

    /// <summary><c>lfItalic</c>.</summary>
    public byte Italic;

    /// <summary><c>lfUnderline</c>.</summary>
    public byte Underline;

    /// <summary><c>lfStrikeOut</c>.</summary>
    public byte StrikeOut;

    /// <summary><c>lfCharSet</c>: <c>DEFAULT_CHARSET</c> for any.</summary>
    public byte CharSet;

    /// <summary><c>lfOutPrecision</c>.</summary>
    public byte OutPrecision;

    /// <summary><c>lfClipPrecision</c>.</summary>
    public byte ClipPrecision;

    /// <summary><c>lfQuality</c>.</summary>
    public byte Quality;

    /// <summary><c>lfPitchAndFamily</c>.</summary>
    public byte PitchAndFamily;

    /// <summary><c>lfFaceName</c>: the face's name, null-terminated, <c>LF_FACESIZE</c> characters at most.</summary>
    public fixed char FaceName[Gdi.FaceSize];
}
