using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Engine.Ignoring;

namespace Oire.Stilion.Engine.Tests.Ignoring;

/// <summary>A <c>.gitignore</c> file's lines read as git reads them.</summary>
public sealed class GitIgnoreParserTests {
    [Fact]
    public void SkipsBlankLinesAndComments() {
        var patterns = GitIgnoreParser.Parse("# build output\n\n   \nbin/\n#obj/\n");

        patterns.Select(pattern => pattern.Glob).Should().Equal("bin");
    }

    [Fact]
    public void ReadsWindowsLineEndingsAndAByteOrderMark() {
        byte[] content = [.. "\uFEFF"u8, .. Encoding.UTF8.GetBytes("*.log\r\n!keep.log\r\n")];

        var patterns = GitIgnoreParser.Parse(content);

        patterns.Select(pattern => pattern.Glob).Should().Equal("*.log", "keep.log");
        patterns[1].IsNegated.Should().BeTrue();
    }

    [Fact]
    public void SplitsTheMarksFromThePattern() {
        var pattern = GitIgnoreParser.ParseLine("!/doc/frotz/")!;

        pattern.Glob.Should().Be("doc/frotz");
        pattern.IsNegated.Should().BeTrue();
        pattern.IsFolderOnly.Should().BeTrue();
        pattern.MatchesNameAtAnyDepth.Should().BeFalse();
    }

    [Theory]
    [InlineData("frotz", true)]
    [InlineData("frotz/", true)]
    [InlineData("/frotz", false)]
    [InlineData("doc/frotz", false)]
    [InlineData("**/frotz", false)]
    public void MatchesANameAtAnyDepthOnlyWithoutASlashButATrailingOne(string line, bool atAnyDepth) =>
        GitIgnoreParser.ParseLine(line)!.MatchesNameAtAnyDepth.Should().Be(atAnyDepth);

    [Fact]
    public void DropsTrailingSpacesUnlessEscaped() {
        GitIgnoreParser.ParseLine("name   ")!.Glob.Should().Be("name");
        GitIgnoreParser.ParseLine(@"name\  ")!.Glob.Should().Be(@"name\ ");
        GitIgnoreParser.ParseLine(@"name\ ")!.Matches("name ", isFolder: false, ignoreCase: false).Should().BeTrue();
    }

    [Fact]
    public void KeepsAnEscapedHashOrBangAsPartOfThePattern() {
        var hash = GitIgnoreParser.ParseLine(@"\#file")!;
        var bang = GitIgnoreParser.ParseLine(@"\!file")!;

        hash.Glob.Should().Be(@"\#file");
        bang.IsNegated.Should().BeFalse();
        bang.Matches("!file", isFolder: false, ignoreCase: false).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("!")]
    [InlineData("/")]
    [InlineData("# comment")]
    public void GivesNoPatternForALineThatMatchesNothing(string line) =>
        GitIgnoreParser.ParseLine(line).Should().BeNull();
}
