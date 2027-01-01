using System.Text;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// Walks once through the lines of one of ripgrep's messages, from one byte offset to the next, and says where the
/// editor has each: it counts UTF-16 code units, and takes <c>\r\n</c>, <c>\n</c> and <c>\r</c> alike for one line
/// break of one character, while ripgrep ends a line at <c>\n</c> alone.
/// </summary>
/// <param name="text">The message's lines.</param>
/// <param name="isSingleByte">Whether each character was one byte, rather than its bytes in UTF-8.</param>
internal sealed class RipgrepLineCursor(string text, bool isSingleByte) {
    private int bytes;

    /// <summary>Where the cursor is in the text.</summary>
    public int Index { get; private set; }

    /// <summary>Where the line it's on starts in the text.</summary>
    public int LineStart { get; private set; }

    /// <summary>How many line breaks are before it.</summary>
    public int LineBreaks { get; private set; }

    /// <summary>How many code units are before it on its line, without the <c>\r</c> of a <c>\r\n</c>.</summary>
    public int Column { get; private set; }

    /// <summary>How many code units are before it, each line break being one.</summary>
    public int Position { get; private set; }

    /// <summary>
    /// Moves on to <paramref name="byteOffset"/>, or past the character it's inside of. An offset before the cursor
    /// leaves it where it is.
    /// </summary>
    /// <returns>Whether the text goes that far.</returns>
    public bool TryMoveTo(int byteOffset) {
        while (bytes < byteOffset) {
            if (Index == text.Length) {
                return false;
            }

            Advance();
        }

        return true;
    }

    /// <summary>Moves past one character.</summary>
    private void Advance() {
        var character = text[Index];
        if (character < 0x80) {
            bytes++;
            Index++;
            if (character == '\r' && Index < text.Length && text[Index] == '\n') {
                // The \n after it is the line break.
                return;
            }

            Position++;
            if (character is '\r' or '\n') {
                LineBreaks++;
                LineStart = Index;
                Column = 0;
            } else {
                Column++;
            }

            return;
        }

        var units = 1;
        if (isSingleByte) {
            bytes++;
        } else {
            _ = Rune.DecodeFromUtf16(text.AsSpan(Index), out var rune, out units);
            bytes += rune.Utf8SequenceLength;
        }

        Index += units;
        Position += units;
        Column += units;
    }
}
