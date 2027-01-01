using AwesomeAssertions;
using Oire.Stilion.Engine.EditorConfig;

namespace Oire.Stilion.Engine.Tests.EditorConfig;

/// <summary>
/// Section globs, with the cases of the EditorConfig core tests
/// (https://github.com/editorconfig/editorconfig-core-test, <c>glob/</c>), each a section name, a
/// file's path relative to the <c>.editorconfig</c>'s folder, and whether it matches.
/// </summary>
public sealed class EditorConfigGlobTests {
    public static TheoryData<string, string, bool> CoreCases() => new() {
        // * matches anything but a slash, a dot file included.
        { "a*e.c", "ace.c", true },
        { "a*e.c", "ae.c", true },
        { "a*e.c", "abcde.c", true },
        { "a*e.c", "a/e.c", false },
        { "*", "a/e.c", true },
        { "*", ".editorconfig", true },
        { "Bar/*", "Bar/foo.txt", true },
        { "Bar/*", "Bar/.editorconfig", true },
        { "Bar/*", "Bar/foo/bar.txt", false },
        { "Bar/*", "sub/Bar/foo.txt", false },
        // ? matches one character but a slash.
        { "som?.c", "some.c", true },
        { "som?.c", "som.c", false },
        { "som?.c", "something.c", false },
        { "som?.c", "som/.c", false },
        // ** matches across slashes.
        { "a**z.c", "a/z.c", true },
        { "a**z.c", "amnz.c", true },
        { "a**z.c", "am/nz.c", true },
        { "a**z.c", "a/mnz.c", true },
        { "a**z.c", "amn/z.c", true },
        { "a**z.c", "a/mn/z.c", true },
        { "b/**z.c", "b/z.c", true },
        { "b/**z.c", "b/mnz.c", true },
        { "b/**z.c", "b/mn/z.c", true },
        { "b/**z.c", "bmnz.c", false },
        { "b/**z.c", "bm/nz.c", false },
        { "b/**z.c", "bmn/z.c", false },
        { "c**/z.c", "c/z.c", true },
        { "c**/z.c", "cmn/z.c", true },
        { "c**/z.c", "c/mn/z.c", true },
        { "c**/z.c", "cmnz.c", false },
        { "c**/z.c", "cm/nz.c", false },
        { "c**/z.c", "c/mnz.c", false },
        { "d/**/z.c", "d/z.c", true },
        { "d/**/z.c", "d/mn/z.c", true },
        { "d/**/z.c", "d/mno/pqr/z.c", true },
        { "d/**/z.c", "dmnz.c", false },
        { "d/**/z.c", "dm/nz.c", false },
        { "d/**/z.c", "d/mnz.c", false },
        { "d/**/z.c", "dmn/z.c", false },
        // [seq] and [!seq], ranges, a dash, a closing bracket.
        { "[ab].a", "a.a", true },
        { "[ab].a", "c.a", false },
        { "[!ab].b", "c.b", true },
        { "[!ab].b", "a.b", false },
        { "[d-g].c", "f.c", true },
        { "[d-g].c", "h.c", false },
        { "[!d-g].d", "h.d", true },
        { "[!d-g].d", "f.d", false },
        { "[abd-g].e", "e.e", true },
        { "[-ab].f", "-.f", true },
        { @"[\]ab].g", "].g", true },
        { "[ab]].g", "b].g", true },
        { @"[!\]ab].g", "c.g", true },
        { @"[!\]ab].g", "].g", false },
        { "[!ab]].g", "c].g", true },
        // A slash in brackets makes them literal.
        { "ab[e/]cd.i", "ab[e/]cd.i", true },
        { "ab[e/]cd.i", "ab/cd.i", false },
        { "ab[e/]cd.i", "abecd.i", false },
        { "ab[/c", "ab[/c", true },
        // Braces.
        { "*.{py,js,html}", "test.py", true },
        { "*.{py,js,html}", "test.js", true },
        { "*.{py,js,html}", "test.html", true },
        { "*.{py,js,html}", "test.pyc", false },
        { "{single}.b", "{single}.b", true },
        { "{single}.b", ".b", false },
        { "{}.c", "{}.c", true },
        { "{}.c", ".c", false },
        { "a{b,c,}.d", "a.d", true },
        { "a{b,c,}.d", "ab.d", true },
        { "a{b,c,}.d", "ac.d", true },
        { "a{b,c,}.d", "a,.d", false },
        { "a{,b,,c,}.e", "a.e", true },
        { "a{,b,,c,}.e", "ab.e", true },
        { "a{,b,,c,}.e", "ac.e", true },
        { "a{,b,,c,}.e", "a,.e", false },
        { "{.f", "{.f", true },
        { "{.f", ".f", false },
        { "{word,{also},this}.g", "word.g", true },
        { "{word,{also},this}.g", "{also}.g", true },
        { "{word,{also},this}.g", "this.g", true },
        { "{word,{also},this}.g", "word,this}.g", false },
        { "{word,{also},this}.g", "{also,this}.g", false },
        { "{{a,b},c}.k", "a.k", true },
        { "{{a,b},c}.k", "b.k", true },
        { "{{a,b},c}.k", "c.k", true },
        { "{{a,b},c}.k", "{{a,b},c}.k", false },
        { "{{a,b},c}.k", "{a,b}.k", false },
        { "{a,{b,c}}.l", "a.l", true },
        { "{a,{b,c}}.l", "b.l", true },
        { "{a,{b,c}}.l", "c.l", true },
        { "{a,{b,c}}.l", "{a,{b,c}}.l", false },
        { "{a,{b,c}}.l", "{b,c}.l", false },
        { "{},b}.h", "{},b}.h", true },
        { "{{,b,c{d}.i", "{{,b,c{d}.i", true },
        { "{{,b,c{d}.i", "{.i", false },
        { "{{,b,c{d}.i", "b.i", false },
        { "{{,b,c{d}.i", "c{d.i", false },
        { "{{,b,c{d}.i", ".i", false },
        { @"{a\,b,cd}.txt", "a,b.txt", true },
        { @"{a\,b,cd}.txt", "a.txt", false },
        { @"{a\,b,cd}.txt", "cd.txt", true },
        { @"{e,\},f}.txt", "e.txt", true },
        { @"{e,\},f}.txt", "}.txt", true },
        { @"{e,\},f}.txt", "f.txt", true },
        { @"{g,\\,i}.txt", "g.txt", true },
        { @"{g,\\,i}.txt", @"\.txt", true },
        { @"{g,\\,i}.txt", "i.txt", true },
        { "{some,a{*c,b}[ef]}.j", "some.j", true },
        { "{some,a{*c,b}[ef]}.j", "abe.j", true },
        { "{some,a{*c,b}[ef]}.j", "abf.j", true },
        { "{some,a{*c,b}[ef]}.j", "abg.j", false },
        { "{some,a{*c,b}[ef]}.j", "ace.j", true },
        { "{some,a{*c,b}[ef]}.j", "acf.j", true },
        { "{some,a{*c,b}[ef]}.j", "acg.j", false },
        { "{some,a{*c,b}[ef]}.j", "abce.j", true },
        { "{some,a{*c,b}[ef]}.j", "abcf.j", true },
        { "{some,a{*c,b}[ef]}.j", "abcg.j", false },
        { "{some,a{*c,b}[ef]}.j", "ae.j", false },
        { "{some,a{*c,b}[ef]}.j", ".j", false },
        // Number ranges, written without leading zeros.
        { "{3..120}", "1", false },
        { "{3..120}", "3", true },
        { "{3..120}", "15", true },
        { "{3..120}", "60", true },
        { "{3..120}", "5a", false },
        { "{3..120}", "120", true },
        { "{3..120}", "121", false },
        { "{3..120}", "060", false },
        { "{aardvark..antelope}", "{aardvark..antelope}", true },
        { "{aardvark..antelope}", "a", false },
        { "{aardvark..antelope}", "aardvark", false },
        { "{aardvark..antelope}", "agreement", false },
        { "{aardvark..antelope}", "antelope", false },
        { "{aardvark..antelope}", "antimatter", false },
        { "中文.txt", "中文.txt", true },
    };

    [Theory]
    [MemberData(nameof(CoreCases))]
    public void MatchesAsTheCoreTestsSay(string glob, string path, bool expected) =>
        new EditorConfigGlob(glob).IsMatch(path).Should().Be(expected, $"[{glob}] against {path}");

    [Theory]
    [InlineData("*.cs", "Program.cs", true)]
    [InlineData("*.cs", "src/deep/Program.cs", true)]
    [InlineData("src/*.cs", "src/Program.cs", true)]
    [InlineData("src/*.cs", "other/src/Program.cs", false)]
    [InlineData("/src/*.cs", "src/Program.cs", true)]
    [InlineData("/Program.cs", "Program.cs", true)]
    [InlineData("/Program.cs", "src/Program.cs", false)]
    [InlineData("**/Program.cs", "Program.cs", true)]
    [InlineData("**/Program.cs", "a/b/Program.cs", true)]
    [InlineData("src/", "src/Program.cs", false)]
    [InlineData("**", "a/b/c.txt", true)]
    public void AGlobWithASlashIsRelativeToItsFolderAndOneWithoutMatchesAtAnyDepth(
        string glob,
        string path,
        bool expected
    ) => new EditorConfigGlob(glob).IsMatch(path).Should().Be(expected);

    [Theory]
    [InlineData("{-1..4}", "-1", true)]
    [InlineData("{-1..4}", "0", true)]
    [InlineData("{-1..4}", "4", true)]
    [InlineData("{-1..4}", "-2", false)]
    [InlineData("{-4..-5}", "-4", false)]
    [InlineData("{3..1}", "2", false)]
    [InlineData("file{1..3}.txt", "file2.txt", true)]
    [InlineData("file{1..3}.txt", "file4.txt", false)]
    [InlineData("{1..2}x{5..6}", "2x5", true)]
    [InlineData("{1..2}x{5..6}", "2x7", false)]
    // A range in a choice the match didn't take is no reason to refuse it.
    [InlineData("{foo,{1..3}}.txt", "foo.txt", true)]
    [InlineData("{foo,{1..3}}.txt", "2.txt", true)]
    [InlineData("{foo,{1..3}}.txt", "4.txt", false)]
    [InlineData("{foo,{1..3}}x{5..6}", "foox5", true)]
    [InlineData("{foo,{1..3}}x{5..6}", "foox7", false)]
    public void MatchesWholeNumbersInARange(string glob, string path, bool expected) =>
        new EditorConfigGlob(glob).IsMatch(path).Should().Be(expected);

    [Theory]
    [InlineData(@"\*.txt", "*.txt", true)]
    [InlineData(@"\*.txt", "a.txt", false)]
    [InlineData(@"\?.txt", "?.txt", true)]
    [InlineData(@"\?.txt", "a.txt", false)]
    [InlineData(@"\[ab\].txt", "[ab].txt", true)]
    [InlineData(@"\[ab\].txt", "a.txt", false)]
    [InlineData(@"\{a,b\}.txt", "{a,b}.txt", true)]
    [InlineData(@"\{a,b\}.txt", "a.txt", false)]
    [InlineData(@"a\#b", "a#b", true)]
    [InlineData(@"[\d].txt", "d.txt", true)]
    [InlineData(@"[\d].txt", "1.txt", false)]
    [InlineData("[*?].txt", "*.txt", true)]
    [InlineData("[*?].txt", "a.txt", false)]
    [InlineData("[_a].txt", "_.txt", true)]
    [InlineData("[_a].txt", "b.txt", false)]
    [InlineData(@"[!_\\].txt", "_.txt", false)]
    [InlineData("[a^#].txt", "^.txt", true)]
    [InlineData("[a[].txt", "[.txt", true)]
    [InlineData(@"[a\-c].txt", "b.txt", false)]
    [InlineData(@"[a\-c].txt", "-.txt", true)]
    [InlineData("a.b(c)+$^|", "a.b(c)+$^|", true)]
    [InlineData("a.b", "axb", false)]
    public void ABackslashAndBracketsMakeCharactersLiteral(string glob, string path, bool expected) =>
        new EditorConfigGlob(glob).IsMatch(path).Should().Be(expected);

    [Theory]
    [InlineData("[z-a].txt", "b.txt")]
    [InlineData("}a{b,c", "ab")]
    [InlineData("[", "[")]
    public void AGlobThatMakesNoPatternMatchesNothingOrItselfButNeverThrows(string glob, string path) {
        var match = () => new EditorConfigGlob(glob).IsMatch(path);

        match.Should().NotThrow();
    }

    [Theory]
    [InlineData("[z-a].txt", false)]
    [InlineData("[a-z_].txt", true)]
    [InlineData("[", true)]
    public void SaysWhetherItMakesAPattern(string glob, bool expected) =>
        new EditorConfigGlob(glob).IsValid.Should().Be(expected);

    [Fact]
    public void AnUnclosedOrEmptyBracketIsLiteral() {
        new EditorConfigGlob("[ab").IsMatch("[ab").Should().BeTrue();
        new EditorConfigGlob("[]").IsMatch("[]").Should().BeTrue();
    }

    [Fact]
    public void TakesLetterCaseIntoAccount() {
        new EditorConfigGlob("*.cs").IsMatch("Program.CS").Should().BeFalse();
        new EditorConfigGlob("Makefile").IsMatch("makefile").Should().BeFalse();
    }

    [Fact]
    public void IgnoresLetterCaseWhenAsked() {
        new EditorConfigGlob("Src/*.cs", ignoreCase: true).IsMatch("src/Program.CS").Should().BeTrue();
        new EditorConfigGlob("*.cs", ignoreCase: true).IsMatch("Program.CSS").Should().BeFalse();
    }

    [Fact]
    public void KeepsItsPattern() => new EditorConfigGlob("*.{cs,vb}").Pattern.Should().Be("*.{cs,vb}");
}
