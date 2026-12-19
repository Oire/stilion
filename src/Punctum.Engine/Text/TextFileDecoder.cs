using System.Globalization;
using System.Text;
using System.Text.Unicode;
using Oire.Punctum.Engine.Utils.Constants;
using UtfUnknown;

namespace Oire.Punctum.Engine.Text;

/// <summary>
/// Reads a text file's bytes into text, finding the encoding and the line ending it was written
/// with, so <see cref="TextFileEncoder"/> can write the text back byte for byte.
/// </summary>
public static class TextFileDecoder {
    /// <summary>
    /// How many bytes outside ASCII the guess of a legacy code page needs. UTF.Unknown guesses
    /// from how often bytes and pairs of bytes come up, which a handful of bytes can't tell: it
    /// takes <c>café</c> for ISO-8859-2 and <c>Zażółć</c> (four such bytes) for Windows-1252. Short
    /// of this, the fallback code page, the user's own, is the better guess.
    /// </summary>
    private const int MinimumNonAsciiBytesToGuess = 8;

    /// <summary>
    /// UTF-16 without a byte order mark: at least one character in this many has a zero high byte
    /// (an ASCII character). Spaces and line breaks alone give that in text of any language.
    /// </summary>
    private const int Utf16AsciiShareDivisor = 8;

    /// <summary>
    /// UTF-16 without a byte order mark: zero high bytes outnumber zero low bytes at least this
    /// many times. A character with a zero low byte (U+0100, U+4E00) is rare; binary data has zeros
    /// on both sides.
    /// </summary>
    private const int Utf16ZeroSideRatio = 4;

    private static readonly UnicodeEncoding StrictUtf16LittleEndian = new(
        bigEndian: false,
        byteOrderMark: false,
        throwOnInvalidBytes: true
    );

    private static readonly UnicodeEncoding StrictUtf16BigEndian = new(
        bigEndian: true,
        byteOrderMark: false,
        throwOnInvalidBytes: true
    );

    /// <summary>
    /// Decodes <paramref name="bytes"/>. With <paramref name="codePage"/>, as that encoding (Reopen
    /// with Encoding). Otherwise a byte order mark picks UTF-8, UTF-16 LE or UTF-16 BE; without one,
    /// the bytes are UTF-8 if they're valid UTF-8. Bytes that aren't are guessed
    /// (<see cref="TextFileProblem.InvalidUtf8"/>): UTF-16 without a byte order mark, then the legacy
    /// code page UTF.Unknown finds when the bytes say enough, then
    /// <paramref name="fallbackCodePage"/>. Bytes are never decoded into replacement characters
    /// when an encoding that keeps them was found: a save would write the replacements over the
    /// file.
    /// </summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="codePage">The encoding to decode with, or null to find it.</param>
    /// <param name="fallbackCodePage">
    /// The code page for bytes that aren't UTF-8 and say too little to guess from; null for the
    /// current culture's ANSI code page, as Notepad falls back to, or Windows-1252 when the culture
    /// has none.
    /// </param>
    /// <returns>The text with every line ending as <c>\n</c>, its format, and any problems.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A code page is out of range.</exception>
    /// <exception cref="NotSupportedException">.NET has no encoding with a code page given.</exception>
    public static DecodedTextFile Decode(
        ReadOnlySpan<byte> bytes,
        int? codePage = null,
        int? fallbackCodePage = null
    ) {
        if (codePage is { } given) {
            return DecodeAs(bytes, given);
        }

        if (TryDecodeWithByteOrderMark(bytes) is { } marked) {
            return marked;
        }

        if (TryDecodeUtf16WithoutByteOrderMark(bytes) is { } utf16) {
            return utf16;
        }

        if (Utf8.IsValid(bytes)) {
            return Create(Encoding.UTF8.GetString(bytes), CodePage.Utf8, hasByteOrderMark: false, []);
        }

        return DecodeGuessed(bytes, fallbackCodePage ?? DefaultFallbackCodePage());
    }

    /// <summary>
    /// The current culture's ANSI code page, or Windows-1252 for a culture with none (one written
    /// only in scripts Windows has no ANSI code page for).
    /// </summary>
    private static int DefaultFallbackCodePage() =>
        CultureInfo.CurrentCulture.TextInfo.ANSICodePage is > 0 and var codePage ? codePage : CodePage.Windows1252;

    /// <summary>
    /// Decodes with the encoding of <paramref name="codePage"/>, skipping its byte order mark if the
    /// bytes start with it.
    /// </summary>
    private static DecodedTextFile DecodeAs(ReadOnlySpan<byte> bytes, int codePage) {
        var encoding = CodePageEncodings.Get(codePage);
        var mark = encoding.Preamble;
        var hasMark = !mark.IsEmpty && bytes.StartsWith(mark);
        var content = hasMark ? bytes[mark.Length..] : bytes;
        var text = DecodeLoosely(encoding, content, out var isLossy);
        return Create(text, codePage, hasMark, isLossy ? [TextFileProblem.Lossy] : []);
    }

    /// <summary>
    /// Decodes bytes that start with a UTF-8 or UTF-16 byte order mark. Bytes after it that aren't
    /// valid in that encoding make the mark a coincidence, and the bytes are decoded as if it
    /// weren't there.
    /// </summary>
    /// <returns>The decoded file, or null when the bytes have no byte order mark, or an invalid one.</returns>
    private static DecodedTextFile? TryDecodeWithByteOrderMark(ReadOnlySpan<byte> bytes) {
        ReadOnlySpan<byte> utf8Mark = [0xEF, 0xBB, 0xBF];
        ReadOnlySpan<byte> utf16LittleEndianMark = [0xFF, 0xFE];
        ReadOnlySpan<byte> utf16BigEndianMark = [0xFE, 0xFF];

        if (bytes.StartsWith(utf8Mark)) {
            var content = bytes[utf8Mark.Length..];
            return Utf8.IsValid(content)
                ? Create(Encoding.UTF8.GetString(content), CodePage.Utf8, hasByteOrderMark: true, [])
                : null;
        }

        if (bytes.StartsWith(utf16LittleEndianMark)) {
            return TryDecodeUtf16WithByteOrderMark(
                bytes[utf16LittleEndianMark.Length..],
                StrictUtf16LittleEndian,
                CodePage.Utf16LittleEndian
            );
        }

        if (bytes.StartsWith(utf16BigEndianMark)) {
            return TryDecodeUtf16WithByteOrderMark(
                bytes[utf16BigEndianMark.Length..],
                StrictUtf16BigEndian,
                CodePage.Utf16BigEndian
            );
        }

        return null;
    }

    /// <summary>Decodes the bytes after a UTF-16 byte order mark.</summary>
    /// <returns>The decoded file, or null when the bytes aren't valid UTF-16.</returns>
    private static DecodedTextFile? TryDecodeUtf16WithByteOrderMark(
        ReadOnlySpan<byte> content,
        Encoding encoding,
        int codePage
    ) =>
        TryDecodeStrictly(encoding, content) is { } text
            ? Create(text, codePage, hasByteOrderMark: true, [])
            : null;

    /// <summary>
    /// Decodes bytes that look like UTF-16 with no byte order mark: an even count, zero high bytes
    /// for the ASCII characters on one side (odd bytes for little-endian, even for big-endian), and
    /// text that decodes cleanly with no control characters but tabs and line and page breaks.
    /// UTF.Unknown doesn't find UTF-16 without a byte order mark. ASCII text in UTF-16 is valid
    /// UTF-8 too, holding NUL characters, so this comes before UTF-8.
    /// </summary>
    /// <returns>The decoded file, or null when the bytes don't look like UTF-16.</returns>
    private static DecodedTextFile? TryDecodeUtf16WithoutByteOrderMark(ReadOnlySpan<byte> bytes) {
        if (bytes.IsEmpty || bytes.Length % 2 != 0) {
            return null;
        }

        int evenZeros = 0, oddZeros = 0;
        for (var i = 0; i < bytes.Length; i += 2) {
            if (bytes[i] == 0) {
                evenZeros++;
            }

            if (bytes[i + 1] == 0) {
                oddZeros++;
            }
        }

        var isBigEndian = evenZeros > oddZeros;
        var highZeros = isBigEndian ? evenZeros : oddZeros;
        var lowZeros = isBigEndian ? oddZeros : evenZeros;
        var characterCount = bytes.Length / 2;
        if (highZeros == 0
            || highZeros * Utf16AsciiShareDivisor < characterCount
            || lowZeros * Utf16ZeroSideRatio > highZeros) {
            return null;
        }

        var text = TryDecodeStrictly(isBigEndian ? StrictUtf16BigEndian : StrictUtf16LittleEndian, bytes);
        if (text is null || !IsPlainText(text)) {
            return null;
        }

        return Create(
            text,
            isBigEndian ? CodePage.Utf16BigEndian : CodePage.Utf16LittleEndian,
            hasByteOrderMark: false,
            [TextFileProblem.InvalidUtf8]
        );
    }

    /// <summary>
    /// Decodes bytes that aren't UTF-8 with the legacy code page UTF.Unknown guesses, if it can, or
    /// else with <paramref name="fallbackCodePage"/>: the first of them that decodes without loss,
    /// or the first of them, <see cref="TextFileProblem.Lossy"/>, when neither does.
    /// </summary>
    private static DecodedTextFile DecodeGuessed(ReadOnlySpan<byte> bytes, int fallbackCodePage) {
        List<int> codePages = [];
        if (GuessCodePage(bytes) is { } guessed) {
            codePages.Add(guessed);
        }

        if (!codePages.Contains(fallbackCodePage)) {
            codePages.Add(fallbackCodePage);
        }

        string? lossyText = null;
        var lossyCodePage = 0;
        foreach (var codePage in codePages) {
            var text = DecodeLoosely(CodePageEncodings.Get(codePage), bytes, out var isLossy);
            if (!isLossy) {
                return Create(text, codePage, hasByteOrderMark: false, [TextFileProblem.InvalidUtf8]);
            }

            if (lossyText is null) {
                lossyText = text;
                lossyCodePage = codePage;
            }
        }

        return Create(
            lossyText!,
            lossyCodePage,
            hasByteOrderMark: false,
            [TextFileProblem.InvalidUtf8, TextFileProblem.Lossy]
        );
    }

    /// <summary>
    /// The legacy code page UTF.Unknown finds for <paramref name="bytes"/>, when they hold enough
    /// bytes outside ASCII to tell (<see cref="MinimumNonAsciiBytesToGuess"/>). ISO-8859-1 is read
    /// as Windows-1252, which extends it, as web browsers do. A Unicode encoding or ASCII is no
    /// guess here: these bytes are neither UTF-8 nor UTF-16, and they aren't ASCII.
    /// </summary>
    /// <returns>The code page, or null when there's no guess to trust.</returns>
    private static int? GuessCodePage(ReadOnlySpan<byte> bytes) {
        var nonAsciiCount = 0;
        foreach (var value in bytes) {
            if (value >= 0x80) {
                nonAsciiCount++;
            }
        }

        if (nonAsciiCount < MinimumNonAsciiBytesToGuess) {
            return null;
        }

        var encoding = CharsetDetector.DetectFromBytes(bytes).Detected?.Encoding;
        if (encoding is null or UTF8Encoding or UnicodeEncoding or UTF32Encoding or ASCIIEncoding) {
            return null;
        }

        return encoding.CodePage == CodePage.Latin1 ? CodePage.Windows1252 : encoding.CodePage;
    }

    /// <summary>
    /// Decodes with <paramref name="encoding"/>, which replaces what it can't decode, and tells
    /// whether encoding the text again gives back <paramref name="bytes"/>.
    /// </summary>
    private static string DecodeLoosely(Encoding encoding, ReadOnlySpan<byte> bytes, out bool isLossy) {
        var text = encoding.GetString(bytes);
        isLossy = !encoding.GetBytes(text).AsSpan().SequenceEqual(bytes);
        return text;
    }

    /// <summary>Decodes with <paramref name="encoding"/>, which throws on invalid bytes.</summary>
    /// <returns>The text, or null when the bytes aren't valid in the encoding.</returns>
    private static string? TryDecodeStrictly(Encoding encoding, ReadOnlySpan<byte> bytes) {
        try {
            return encoding.GetString(bytes);
        } catch (DecoderFallbackException) {
            return null;
        }
    }

    /// <summary>
    /// Whether <paramref name="text"/> holds no control character but tab, line feed, vertical tab,
    /// form feed and carriage return.
    /// </summary>
    private static bool IsPlainText(string text) {
        foreach (var character in text) {
            if (character < ' ' && character is not ('\t' or '\n' or '\v' or '\f' or '\r')) {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The decoded file for <paramref name="text"/> as decoded, its line endings not yet turned into
    /// <c>\n</c>: finds the line ending and adds <see cref="TextFileProblem.MixedLineEndings"/> and
    /// <see cref="TextFileProblem.Binary"/> to <paramref name="problems"/> when they apply.
    /// </summary>
    private static DecodedTextFile Create(
        string text,
        int codePage,
        bool hasByteOrderMark,
        IReadOnlyList<TextFileProblem> problems
    ) {
        List<TextFileProblem> found = [.. problems];
        var lines = NormalizeLineEndings(text, out var lineEnding, out var isMixed);
        if (isMixed) {
            found.Add(TextFileProblem.MixedLineEndings);
        }

        if (lines.Contains('\0', StringComparison.Ordinal)) {
            found.Add(TextFileProblem.Binary);
        }

        return new DecodedTextFile(lines, new TextFileFormat(codePage, hasByteOrderMark, lineEnding), found);
    }

    /// <summary>
    /// Turns every line ending (<c>\r\n</c>, <c>\r</c> or <c>\n</c>) into <c>\n</c> and finds the one
    /// the text uses: <see cref="LineEnding.Lf"/> for text with no line break, or with more than
    /// one kind (<paramref name="isMixed"/>).
    /// </summary>
    private static string NormalizeLineEndings(string text, out LineEnding lineEnding, out bool isMixed) {
        lineEnding = LineEnding.Lf;
        isMixed = false;
        if (!text.Contains('\r', StringComparison.Ordinal)) {
            return text;
        }

        int crLfCount = 0, crCount = 0, lfCount = 0;
        for (var i = 0; i < text.Length; i++) {
            if (text[i] == '\r') {
                if (i + 1 < text.Length && text[i + 1] == '\n') {
                    crLfCount++;
                    i++;
                } else {
                    crCount++;
                }
            } else if (text[i] == '\n') {
                lfCount++;
            }
        }

        isMixed = (crLfCount > 0 ? 1 : 0) + (crCount > 0 ? 1 : 0) + (lfCount > 0 ? 1 : 0) > 1;
        if (!isMixed) {
            lineEnding = crLfCount > 0 ? LineEnding.CrLf : LineEnding.Cr;
        }

        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', ControlText.LineBreak);
    }
}
