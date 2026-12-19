namespace Oire.Punctum.Engine.Text;

/// <summary>Something about a decoded file the user should hear of, or be asked about.</summary>
public enum TextFileProblem {
    /// <summary>
    /// The file mixes line endings. Its text has every one as <c>\n</c>, and its format has
    /// <see cref="LineEnding.Lf"/>, so a save writes LF throughout.
    /// </summary>
    MixedLineEndings,

    /// <summary>The text holds NUL characters, which text files don't: the file is likely binary.</summary>
    Binary,

    /// <summary>
    /// The file has no byte order mark and isn't UTF-8 text, so its encoding is a guess: UTF-16
    /// without a byte order mark, a legacy code page the bytes point to, or the fallback code page.
    /// </summary>
    InvalidUtf8,

    /// <summary>
    /// Encoding the text again wouldn't give back the bytes it was read from: some bytes don't
    /// stand for a character in the encoding, so a save would change them.
    /// </summary>
    Lossy,
}
