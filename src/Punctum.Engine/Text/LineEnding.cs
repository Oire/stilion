namespace Oire.Punctum.Engine.Text;

/// <summary>The line ending a text file uses.</summary>
public enum LineEnding {
    /// <summary><c>\n</c>, as on Linux and macOS; the default for a file with no line break.</summary>
    Lf,

    /// <summary><c>\r\n</c>, as on Windows.</summary>
    CrLf,

    /// <summary><c>\r</c> alone, as on classic Mac OS.</summary>
    Cr,
}
