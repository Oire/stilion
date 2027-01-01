using AwesomeAssertions;
using Oire.Stilion.Search;

namespace Oire.Stilion.Tests.Search;

/// <summary>What is typed in Quick Open: which colons are a line and a column, and which belong to the name.</summary>
public sealed class QuickOpenQueryTests {
    [Theory]
    [InlineData("", "", null, null)]
    [InlineData("main.cs", "main.cs", null, null)]
    [InlineData("main.cs:12", "main.cs", 12, null)]
    [InlineData("main.cs:12:5", "main.cs", 12, 5)]
    [InlineData(" main.cs :12 ", "main.cs", 12, null)]
    // Still typing.
    [InlineData(":", "", null, null)]
    [InlineData("main.cs:", "main.cs", null, null)]
    [InlineData("main.cs:12:", "main.cs", 12, null)]
    // The current file.
    [InlineData(":5", "", 5, null)]
    [InlineData(":5:2", "", 5, 2)]
    [InlineData(":5:", "", 5, null)]
    // A drive letter, and colons elsewhere.
    [InlineData(@"C:\work\main.cs", @"C:\work\main.cs", null, null)]
    [InlineData(@"C:\work\main.cs:12:5", @"C:\work\main.cs", 12, 5)]
    [InlineData("a:b", "a:b", null, null)]
    [InlineData("a:12b", "a:12b", null, null)]
    [InlineData("a:b:12", "a:b", 12, null)]
    [InlineData("a:1:2:3", "a:1", 2, 3)]
    [InlineData("a:-1", "a:-1", null, null)]
    [InlineData("a:١٢", "a:١٢", null, null)]
    // As on the command line.
    [InlineData("a:0:0", "a", 1, 1)]
    [InlineData("a:99999999999", "a", Int32.MaxValue, null)]
    public void TakesOnlyNumbersAtTheEndForAPlace(string typed, string name, int? line, int? column) =>
        QuickOpenQuery.Parse(typed).Should().Be(new QuickOpenQuery(name, line, column));

    [Fact]
    public void ALineWithNoNameIsTheCurrentFiles() {
        QuickOpenQuery.Parse(":5").IsLineAlone.Should().BeTrue();
        QuickOpenQuery.Parse(":").IsLineAlone.Should().BeFalse();
        QuickOpenQuery.Parse("a:5").IsLineAlone.Should().BeFalse();
    }
}
