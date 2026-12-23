namespace Oire.Stilion.Engine.Utils.Constants;

/// <summary>
/// The code pages the text files' decoding and encoding name on their own, as .NET numbers them
/// (<see cref="System.Text.Encoding.CodePage"/>, the same numbers as Windows').
/// </summary>
public static class CodePage {
    /// <summary>UTF-8.</summary>
    public const int Utf8 = 65001;

    /// <summary>UTF-16, little-endian.</summary>
    public const int Utf16LittleEndian = 1200;

    /// <summary>UTF-16, big-endian.</summary>
    public const int Utf16BigEndian = 1201;

    /// <summary>
    /// Windows-1252, Western European: the fallback when the culture names no ANSI code page, and
    /// what ISO-8859-1 is read as, as web browsers do (the WHATWG Encoding Standard).
    /// </summary>
    public const int Windows1252 = 1252;

    /// <summary>ISO-8859-1, Latin-1, which <see cref="Windows1252"/> extends.</summary>
    public const int Latin1 = 28591;
}
