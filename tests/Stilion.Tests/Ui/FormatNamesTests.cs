using AwesomeAssertions;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Ui;

namespace Oire.Stilion.Tests.Ui;

public sealed class FormatNamesTests {
    [Theory]
    [InlineData(65001, false, "UTF-8")]
    [InlineData(65001, true, "UTF-8 with BOM")]
    [InlineData(1200, true, "UTF-16 LE")]
    [InlineData(1201, true, "UTF-16 BE")]
    [InlineData(1252, false, "Windows-1252")]
    [InlineData(1251, false, "Windows-1251")]
    [InlineData(28592, false, "ISO-8859-2")]
    [InlineData(20866, false, "KOI8-R")]
    [InlineData(54321, false, "Code page 54321")]
    public void NamesTheEncoding(int codePage, bool hasByteOrderMark, string name) =>
        FormatNames.OfEncoding(new TextFileFormat(codePage, hasByteOrderMark, LineEnding.Lf)).Should().Be(name);

    [Theory]
    [InlineData(LineEnding.Lf, "LF")]
    [InlineData(LineEnding.CrLf, "CRLF")]
    [InlineData(LineEnding.Cr, "CR")]
    public void NamesTheLineEnding(LineEnding lineEnding, string name) =>
        FormatNames.OfLineEnding(lineEnding).Should().Be(name);

    [Fact]
    public void RejectsWhatItCanNotName() {
        ((Action)(() => FormatNames.OfEncoding(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => FormatNames.OfLineEnding((LineEnding)9))).Should().Throw<ArgumentOutOfRangeException>();
    }
}
