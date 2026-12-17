using AwesomeAssertions;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Engine.Utils.Constants;

namespace Oire.Punctum.Engine.Tests.Text;

public sealed class TextFileEncoderTests {
    /// <summary>
    /// Files to round-trip, as (what the file is, its text with its own line endings, code page,
    /// whether it has a byte order mark, the line ending it should be read with).
    /// </summary>
    public static TheoryData<string, string, int, bool, LineEnding> RoundTrips => new() {
        { "UTF-8, LF", "first line\nsecond line\n", CodePage.Utf8, false, LineEnding.Lf },
        { "UTF-8 with BOM, CRLF", "first line\r\nsecond line\r\n", CodePage.Utf8, true, LineEnding.CrLf },
        {
            "UTF-16 LE with BOM, CRLF",
            "first line\r\nвторая строка\r\n",
            CodePage.Utf16LittleEndian,
            true,
            LineEnding.CrLf
        },
        { "UTF-16 BE with BOM, LF", "first line\nвторая строка\n", CodePage.Utf16BigEndian, true, LineEnding.Lf },
        { "UTF-8, CR", "first line\rsecond line\r", CodePage.Utf8, false, LineEnding.Cr },
        { "empty", "", CodePage.Utf8, false, LineEnding.Lf },
        { "empty with BOM", "", CodePage.Utf8, true, LineEnding.Lf },
        { "no final line ending", "first line\r\nsecond line", CodePage.Utf8, false, LineEnding.CrLf },
        { "emoji", "smile 😀\nthumbs 👍🏽\n", CodePage.Utf8, false, LineEnding.Lf },
        { "emoji in UTF-16 LE", "smile 😀\r\nthumbs 👍🏽\r\n", CodePage.Utf16LittleEndian, true, LineEnding.CrLf },
        { "ending in CRLF CRLF", "first line\r\nsecond line\r\n\r\n", CodePage.Utf8, false, LineEnding.CrLf },
        { "a vertical tab", "soft\vbreak\nnext line\n", CodePage.Utf8, false, LineEnding.Lf },
    };

    [Theory]
    [MemberData(nameof(RoundTrips))]
    public void AFileDecodedAndEncodedIsTheSameByteForByte(
        string file,
        string text,
        int codePage,
        bool hasByteOrderMark,
        LineEnding lineEnding
    ) {
        var bytes = TestEncodings.Bytes(text, codePage, hasByteOrderMark);

        var decoded = TextFileDecoder.Decode(bytes);

        decoded.Format.Should().Be(new TextFileFormat(codePage, hasByteOrderMark, lineEnding), file);
        decoded.Problems.Should().BeEmpty(file);
        decoded.Text.Should().NotContain("\r", file);
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().Equal(bytes, file);
    }

    [Fact]
    public void LineBreaksTakeTheFormatsLineEnding() {
        TextFileEncoder.Encode("a\nb\n", new TextFileFormat(CodePage.Utf8, false, LineEnding.CrLf))
            .Should().Equal("a\r\nb\r\n"u8.ToArray());
        TextFileEncoder.Encode("a\nb\n", new TextFileFormat(CodePage.Utf8, false, LineEnding.Cr))
            .Should().Equal("a\rb\r"u8.ToArray());
        TextFileEncoder.Encode("a\nb\n", new TextFileFormat(CodePage.Utf8, false, LineEnding.Lf))
            .Should().Equal("a\nb\n"u8.ToArray());
    }

    [Fact]
    public void AVerticalTabPassesThroughUntouched() {
        TextFileFormat format = new(CodePage.Utf8, false, LineEnding.CrLf);

        var bytes = TextFileEncoder.Encode("soft\vbreak\nnext", format);

        bytes.Should().Equal("soft\vbreak\r\nnext"u8.ToArray());
    }

    [Fact]
    public void TheByteOrderMarkComesFirst() {
        TextFileEncoder.Encode("x", new TextFileFormat(CodePage.Utf8, true, LineEnding.Lf))
            .Should().Equal([0xEF, 0xBB, 0xBF, (byte)'x']);
        TextFileEncoder.Encode("x", new TextFileFormat(CodePage.Utf16LittleEndian, true, LineEnding.Lf))
            .Should().Equal([0xFF, 0xFE, (byte)'x', 0]);
        TextFileEncoder.Encode("x", new TextFileFormat(CodePage.Utf16BigEndian, true, LineEnding.Lf))
            .Should().Equal([0xFE, 0xFF, 0, (byte)'x']);
    }

    [Fact]
    public void ALegacyCodePageEncodesTheText() {
        const string Text = "Привет, мир!\nВторая строка.";

        var bytes = TextFileEncoder.Encode(Text, new TextFileFormat(1251, false, LineEnding.CrLf));

        bytes.Should().Equal(TestEncodings.Get(1251).GetBytes(Text.Replace("\n", "\r\n", StringComparison.Ordinal)));
    }

    [Fact]
    public void AnUnknownLineEndingThrows() {
        var encode = () => TextFileEncoder.Encode("x", new TextFileFormat(CodePage.Utf8, false, (LineEnding)42));

        encode.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AnUnknownCodePageThrows() {
        var encode = () => TextFileEncoder.Encode("x", new TextFileFormat(12345, false, LineEnding.Lf));

        encode.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void EncodesExactlyWhatTheCodePageHolds() {
        TextFileFormat windows1251 = new(1251, false, LineEnding.CrLf);

        TextFileEncoder.TryEncodeExactly("Привет\nмир\n", windows1251)
            .Should().Equal(TextFileEncoder.Encode("Привет\nмир\n", windows1251));
        TextFileEncoder.TryEncodeExactly("x\n", new TextFileFormat(CodePage.Utf8, true, LineEnding.Lf))
            .Should().Equal([0xEF, 0xBB, 0xBF, (byte)'x', (byte)'\n'], "the byte order mark comes first");
        TextFileEncoder.TryEncodeExactly("😀\n", new TextFileFormat(CodePage.Utf16BigEndian, false, LineEnding.Lf))
            .Should().Equal(TextFileEncoder.Encode("😀\n", new TextFileFormat(CodePage.Utf16BigEndian, false, LineEnding.Lf)));
    }

    [Theory]
    [InlineData("Привет", CodePage.Windows1252)]
    [InlineData("caf\u00e9 \u0100", CodePage.Windows1252)]
    [InlineData("\u0105", 1251)]
    public void RefusesTextTheCodePageCannotHold(string text, int codePage) {
        TextFileFormat format = new(codePage, false, LineEnding.Lf);

        TextFileEncoder.TryEncodeExactly(text, format).Should().BeNull(
            "Encode would write a replacement or a closest match, such as A for \u0100"
        );
        TextFileEncoder.Encode(text, format).Should().NotBeEmpty("Encode itself still writes it");
    }

    // Built here: a test's arguments come through a serializer that makes a lone surrogate U+FFFD.
    [Theory]
    [InlineData(CodePage.Utf8)]
    [InlineData(CodePage.Utf16LittleEndian)]
    [InlineData(CodePage.Utf16BigEndian)]
    public void RefusesALoneSurrogate(int codePage) {
        var text = "lone " + (char)0xD800 + " surrogate";

        TextFileEncoder.TryEncodeExactly(text, new TextFileFormat(codePage, true, LineEnding.Lf)).Should().BeNull();
    }
}
