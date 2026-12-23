using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Tests.Text;

public sealed class TextFileDecoderTests {
    private const int Windows1251 = 1251;
    private const int ShiftJis = 932;

    /// <summary>A few lines of Russian, to save in Windows-1251.</summary>
    private const string Russian =
        "Привет, мир! Это проверка кодировки.\r\n"
        + "Вторая строка текста на русском языке.\r\n"
        + "Третья строка: съешь же ещё этих мягких французских булок.\r\n";

    /// <summary>A few lines of French, to save in Windows-1252.</summary>
    private const string French =
        "Bonjour à tous, voici un texte écrit en français.\n"
        + "Le cœur a ses raisons que la raison ne connaît point.\n"
        + "Ça va très bien, merci beaucoup, à bientôt.\n";

    [Fact]
    public void MixedLineEndingsBecomeLfAndAreReported() {
        var decoded = TextFileDecoder.Decode("one\r\ntwo\nthree\rfour\r\n"u8);

        decoded.Text.Should().Be("one\ntwo\nthree\nfour\n");
        decoded.Format.Should().Be(new TextFileFormat(CodePage.Utf8, false, LineEnding.Lf));
        decoded.Problems.Should().Equal(TextFileProblem.MixedLineEndings);
        decoded.Has(TextFileProblem.MixedLineEndings).Should().BeTrue();
    }

    [Fact]
    public void ALoneCrInACrLfFileMakesTheEndingsMixed() {
        var decoded = TextFileDecoder.Decode("one\rstill one\r\ntwo\r\n"u8);

        decoded.Text.Should().Be("one\nstill one\ntwo\n");
        decoded.Format.LineEnding.Should().Be(LineEnding.Lf);
        decoded.Problems.Should().Equal(TextFileProblem.MixedLineEndings);
    }

    [Fact]
    public void TextWithNoLineBreakGetsLf() {
        var decoded = TextFileDecoder.Decode("no line break here"u8);

        decoded.Format.Should().Be(new TextFileFormat(CodePage.Utf8, false, LineEnding.Lf));
        decoded.Problems.Should().BeEmpty();
    }

    [Fact]
    public void NulBytesMeanBinary() {
        byte[] bytes = [0x7F, (byte)'E', (byte)'L', (byte)'F', 2, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0x3E, 0];

        var decoded = TextFileDecoder.Decode(bytes);

        decoded.Problems.Should().Equal(TextFileProblem.Binary);
        decoded.Text.Should().Contain("\0");
    }

    [Fact]
    public void NulBytesInUtf16AreNotBinary() {
        var decoded = TextFileDecoder.Decode(TestEncodings.Bytes("plain text\n", CodePage.Utf16LittleEndian, true));

        decoded.Text.Should().Be("plain text\n");
        decoded.Problems.Should().BeEmpty();
    }

    [Fact]
    public void InvalidUtf8IsReportedAndTakesTheFallbackCodePage() {
        byte[] bytes = [(byte)'a', (byte)'b', 0xFF, (byte)'c', 0xC3, (byte)'('];

        var decoded = TextFileDecoder.Decode(bytes, fallbackCodePage: CodePage.Windows1252);

        decoded.Problems.Should().Equal(TextFileProblem.InvalidUtf8);
        decoded.Format.Should().Be(new TextFileFormat(CodePage.Windows1252, false, LineEnding.Lf));
        decoded.Text.Should().Be("abÿcÃ(");
        decoded.Text.Should().NotContain("\uFFFD");
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().Equal(bytes);
    }

    [Fact]
    public void RussianInWindows1251IsGuessedAndRoundTrips() {
        var bytes = TestEncodings.Bytes(Russian, Windows1251);

        // The fallback is another code page, so only the guess can find Windows-1251.
        var decoded = TextFileDecoder.Decode(bytes, fallbackCodePage: CodePage.Windows1252);

        decoded.Format.Should().Be(new TextFileFormat(Windows1251, false, LineEnding.CrLf));
        decoded.Problems.Should().Equal(TextFileProblem.InvalidUtf8);
        decoded.Text.Should().Be(Russian.Replace("\r\n", "\n", StringComparison.Ordinal));
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().Equal(bytes);
    }

    [Fact]
    public void FrenchInWindows1252IsGuessedAndRoundTrips() {
        var bytes = TestEncodings.Bytes(French, CodePage.Windows1252);

        var decoded = TextFileDecoder.Decode(bytes, fallbackCodePage: Windows1251);

        decoded.Format.Should().Be(new TextFileFormat(CodePage.Windows1252, false, LineEnding.Lf));
        decoded.Problems.Should().Equal(TextFileProblem.InvalidUtf8);
        decoded.Text.Should().Be(French);
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().Equal(bytes);
    }

    [Fact]
    public void ShortTextTakesTheFallbackCodePage() {
        // One byte outside ASCII: UTF.Unknown would call it ISO-8859-2.
        var bytes = TestEncodings.Bytes("café", CodePage.Windows1252);

        var decoded = TextFileDecoder.Decode(bytes, fallbackCodePage: Windows1251);

        decoded.Format.CodePage.Should().Be(Windows1251);
        decoded.Text.Should().Be("cafй");
        decoded.Problems.Should().Equal(TextFileProblem.InvalidUtf8);
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().Equal(bytes);
    }

    [Fact]
    public void TheDefaultFallbackIsTheCulturesAnsiCodePage() {
        var bytes = TestEncodings.Bytes("Ёж", Windows1251);
        var culture = CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");

            var decoded = TextFileDecoder.Decode(bytes);

            decoded.Format.CodePage.Should().Be(Windows1251);
            decoded.Text.Should().Be("Ёж");
        } finally {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void ACultureWithNoAnsiCodePageFallsBackToWindows1252() {
        var bytes = TestEncodings.Bytes("café", CodePage.Windows1252);
        var culture = CultureInfo.CurrentCulture;
        try {
            // Hindi is written only in a script Windows has no ANSI code page for.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hi-IN");
            Assert.SkipWhen(
                CultureInfo.CurrentCulture.TextInfo.ANSICodePage != 0,
                "This system gives Hindi an ANSI code page."
            );

            var decoded = TextFileDecoder.Decode(bytes);

            decoded.Format.CodePage.Should().Be(CodePage.Windows1252);
            decoded.Text.Should().Be("café");
        } finally {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData(CodePage.Utf16LittleEndian)]
    [InlineData(CodePage.Utf16BigEndian)]
    public void Utf16WithoutAByteOrderMarkIsGuessed(int codePage) {
        const string Text = "Hello, world.\r\nПривет, мир.\r\n";
        var bytes = TestEncodings.Bytes(Text, codePage);

        var decoded = TextFileDecoder.Decode(bytes);

        decoded.Format.Should().Be(new TextFileFormat(codePage, false, LineEnding.CrLf));
        decoded.Problems.Should().Equal(TextFileProblem.InvalidUtf8);
        decoded.Text.Should().Be("Hello, world.\nПривет, мир.\n");
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().Equal(bytes);
    }

    [Fact]
    public void ZerosOnBothSidesAreNotUtf16() {
        byte[] bytes = [0, 0, (byte)'a', 0, 0, (byte)'b', 0, 0];

        var decoded = TextFileDecoder.Decode(bytes);

        decoded.Format.CodePage.Should().Be(CodePage.Utf8);
        decoded.Problems.Should().Equal(TextFileProblem.Binary);
    }

    [Fact]
    public void ADecodingThatCantRoundTripIsLossy() {
        byte[] bytes = [(byte)'a', 0xFF, (byte)'b'];

        var decoded = TextFileDecoder.Decode(bytes, codePage: CodePage.Utf8);

        decoded.Problems.Should().Equal(TextFileProblem.Lossy);
        decoded.Text.Should().Be("a\uFFFDb");
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().NotEqual(bytes);
    }

    [Fact]
    public void AGuessThatCantRoundTripIsLossy() {
        // A Shift-JIS lead byte with nothing after it.
        byte[] bytes = [(byte)'a', 0x81];

        var decoded = TextFileDecoder.Decode(bytes, fallbackCodePage: ShiftJis);

        decoded.Format.CodePage.Should().Be(ShiftJis);
        decoded.Problems.Should().Equal(TextFileProblem.InvalidUtf8, TextFileProblem.Lossy);
    }

    [Fact]
    public void TheSameBytesReopenInEachCodePage() {
        var bytes = TestEncodings.Bytes(Russian, Windows1251);

        var asWindows1252 = TextFileDecoder.Decode(bytes, codePage: CodePage.Windows1252);
        var asWindows1251 = TextFileDecoder.Decode(bytes, codePage: Windows1251);

        asWindows1252.Format.Should().Be(new TextFileFormat(CodePage.Windows1252, false, LineEnding.CrLf));
        asWindows1252.Text.Should().Be(
            TestEncodings.Get(CodePage.Windows1252).GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal)
        );
        asWindows1252.Problems.Should().BeEmpty();
        asWindows1251.Format.Should().Be(new TextFileFormat(Windows1251, false, LineEnding.CrLf));
        asWindows1251.Text.Should().Be(Russian.Replace("\r\n", "\n", StringComparison.Ordinal));
        asWindows1251.Problems.Should().BeEmpty();
    }

    [Fact]
    public void FrenchReopensInWindows1252() {
        var bytes = TestEncodings.Bytes(French, CodePage.Windows1252);

        var decoded = TextFileDecoder.Decode(bytes, codePage: CodePage.Windows1252);

        decoded.Text.Should().Be(French);
        decoded.Problems.Should().BeEmpty();
    }

    [Fact]
    public void AGivenCodePageSkipsItsByteOrderMark() {
        var bytes = TestEncodings.Bytes("text\n", CodePage.Utf8, true);

        var decoded = TextFileDecoder.Decode(bytes, codePage: CodePage.Utf8);

        decoded.Text.Should().Be("text\n");
        decoded.Format.Should().Be(new TextFileFormat(CodePage.Utf8, true, LineEnding.Lf));
        decoded.Problems.Should().BeEmpty();
    }

    [Fact]
    public void AByteOrderMarkFollowedByInvalidBytesIsNoByteOrderMark() {
        byte[] bytes = [0xEF, 0xBB, 0xBF, (byte)'a', 0xFF];

        var decoded = TextFileDecoder.Decode(bytes, fallbackCodePage: CodePage.Windows1252);

        decoded.Format.Should().Be(new TextFileFormat(CodePage.Windows1252, false, LineEnding.Lf));
        decoded.Text.Should().Be("ï»¿aÿ");
        decoded.Problems.Should().Equal(TextFileProblem.InvalidUtf8);
        TextFileEncoder.Encode(decoded.Text, decoded.Format).Should().Equal(bytes);
    }

    [Fact]
    public void AnUnknownCodePageThrows() {
        var decode = () => TextFileDecoder.Decode("text"u8.ToArray(), codePage: 12345);

        decode.Should().Throw<NotSupportedException>();
    }
}
