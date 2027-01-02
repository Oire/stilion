using AwesomeAssertions;
using Oire.Stilion.Services.Associations;

namespace Oire.Stilion.Tests.Services.Associations;

/// <summary>What <see cref="FileTypeParser"/> makes of the types the user types.</summary>
public sealed class FileTypeParserTests {
    [Fact]
    public void TypesAreSplitAtSpacesCommasAndSemicolons() {
        FileTypeParser.Split(" .foo, bar;baz\u00A0.qux\t,, quux ").Should().Equal(".foo", "bar", "baz", ".qux", "quux");
        FileTypeParser.Split(" , ").Should().BeEmpty();
    }

    [Theory]
    [InlineData(".foo", ".foo")]
    [InlineData("FOO", ".foo")]
    [InlineData("c++", ".c++")]
    [InlineData("7z", ".7z")]
    [InlineData("заметки", ".заметки")]
    public void ATypeMayBeTypedWithItsDotOrWithout(string typed, string extension) =>
        FileTypeParser.Parse(typed).Should().Be(extension);

    // Windows goes by what comes after the last dot alone.
    [Theory]
    [InlineData(".")]
    [InlineData("..foo")]
    [InlineData("tar.gz")]
    [InlineData("*.foo")]
    [InlineData(@"src\foo")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("foo?")]
    [InlineData("\"foo\"")]
    public void WhatCantBeATypeIsNone(string typed) => FileTypeParser.Parse(typed).Should().BeNull();

    [Fact]
    public void ATypeLongerThanAnyIsNone() {
        FileTypeParser.Parse(new string('a', 64)).Should().NotBeNull();
        FileTypeParser.Parse(new string('a', 65)).Should().BeNull();
    }

    [Theory]
    [InlineData(".exe", true)]
    [InlineData(".com", true)]
    [InlineData(".bat", true)]
    [InlineData(".cmd", true)]
    [InlineData(".msi", true)]
    [InlineData(".scr", true)]
    [InlineData(".lnk", true)]
    [InlineData(".js", false)]
    [InlineData(".ps1", false)]
    [InlineData(".html", false)]
    [InlineData(".foo", false)]
    public void WhatWindowsRunsIsItsOwnAndScriptsArent(string extension, bool isOfWindows) =>
        FileTypeParser.IsOfWindows(extension).Should().Be(isOfWindows);

    [Fact]
    public void NoKindHasATypeOfWindows() =>
        FileKindCatalog.GetKinds().SelectMany(static kind => kind.Extensions).Should().NotContain(extension => FileTypeParser.IsOfWindows(extension));
}
