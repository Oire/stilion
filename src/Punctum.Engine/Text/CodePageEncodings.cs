using System.Text;

namespace Oire.Punctum.Engine.Text;

/// <summary>
/// The encodings text files are read and written with, found by code page. .NET itself knows only
/// UTF-8, UTF-16, UTF-32, ASCII and Latin-1; the legacy code pages (Windows-1251, Shift-JIS and the
/// rest) come from <see cref="CodePagesEncodingProvider"/>, part of .NET, which this registers once,
/// before the first encoding is looked up.
/// </summary>
internal static class CodePageEncodings {
    static CodePageEncodings() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// The encoding of <paramref name="codePage"/>, which replaces what it can't decode or encode
    /// rather than throwing.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The code page is out of range.</exception>
    /// <exception cref="NotSupportedException">.NET has no encoding with that code page.</exception>
    public static Encoding Get(int codePage) => Encoding.GetEncoding(codePage);

    /// <summary>
    /// The encoding of <paramref name="codePage"/>, which throws <see cref="EncoderFallbackException"/>
    /// on a character it can't encode, rather than writing its closest match or its replacement
    /// character, and replaces what it can't decode.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The code page is out of range.</exception>
    /// <exception cref="NotSupportedException">.NET has no encoding with that code page.</exception>
    public static Encoding GetExact(int codePage) =>
        Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
}
