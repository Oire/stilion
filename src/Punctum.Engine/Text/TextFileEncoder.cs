using Oire.Punctum.Engine.Utils.Constants;

namespace Oire.Punctum.Engine.Text;

/// <summary>
/// Writes text as a text file's bytes, in the format <see cref="TextFileDecoder"/> read it in, so a
/// file opened and saved unchanged is the same byte for byte.
/// </summary>
public static class TextFileEncoder {
    /// <summary>
    /// Encodes <paramref name="text"/>: every <c>\n</c> becomes the format's line ending, the byte
    /// order mark comes first if the format has one, and the text is encoded with the format's code
    /// page. Every other character, a vertical tab (U+000B) or a lone <c>\r</c> among them, passes
    /// through untouched. A character the code page can't hold becomes its closest match or its
    /// replacement character, as the code page defines.
    /// </summary>
    /// <param name="text">The text, every line break as <c>\n</c>.</param>
    /// <param name="format">How to store it.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The code page is out of range, or the line ending isn't one of <see cref="LineEnding"/>'s.
    /// </exception>
    /// <exception cref="NotSupportedException">.NET has no encoding with the format's code page.</exception>
    public static byte[] Encode(string text, TextFileFormat format) {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(format);

        var lines = format.LineEnding switch {
            LineEnding.Lf => text,
            LineEnding.CrLf => text.Replace("\n", "\r\n", StringComparison.Ordinal),
            LineEnding.Cr => text.Replace(ControlText.LineBreak, '\r'),
            _ => throw new ArgumentOutOfRangeException(
                nameof(format),
                format.LineEnding,
                "The line ending isn't one of LineEnding's."
            ),
        };

        var encoding = CodePageEncodings.Get(format.CodePage);
        var mark = format.HasByteOrderMark ? encoding.Preamble : [];
        var bytes = new byte[mark.Length + encoding.GetByteCount(lines)];
        mark.CopyTo(bytes);
        encoding.GetBytes(lines, bytes.AsSpan(mark.Length));
        return bytes;
    }
}
