using AwesomeAssertions;
using Oire.Stilion.Engine.Ignoring;

namespace Oire.Stilion.Engine.Tests.Ignoring;

/// <summary>
/// Patterns matched as git matches them: the examples of git's own documentation
/// (https://git-scm.com/docs/gitignore), and git's <c>wildmatch</c> on wildcards, sets and stars.
/// </summary>
public sealed class IgnorePatternTests {
    private static IgnorePattern Pattern(string line) =>
        GitIgnoreParser.ParseLine(line) ?? throw new InvalidOperationException($"\"{line}\" is no pattern.");

    private static bool File(string line, string path) => Pattern(line).Matches(path, isFolder: false, ignoreCase: false);

    private static bool Folder(string line, string path) => Pattern(line).Matches(path, isFolder: true, ignoreCase: false);

    [Fact]
    public void HelloStarMatchesANameBeginningWithHelloAtAnyDepth() {
        // "The pattern hello.* matches any file or directory whose name begins with hello."
        File("hello.*", "hello.txt").Should().BeTrue();
        File("hello.*", "a/hello.java").Should().BeTrue();
        Folder("hello.*", "a/b/hello.d").Should().BeTrue();
        File("hello.*", "hello").Should().BeFalse();
    }

    [Fact]
    public void ALeadingSlashAnchorsThePatternToItsFolder() {
        // "/hello.* ... matches hello.txt, hello.c but not a/hello.java."
        File("/hello.*", "hello.txt").Should().BeTrue();
        File("/hello.*", "hello.c").Should().BeTrue();
        File("/hello.*", "a/hello.java").Should().BeFalse();
    }

    [Fact]
    public void ATrailingSlashMatchesFoldersOnly() {
        // "The pattern foo/ will match a directory foo ... but will not match a regular file or a symbolic link foo."
        Folder("foo/", "foo").Should().BeTrue();
        Folder("foo/", "a/foo").Should().BeTrue();
        File("foo/", "foo").Should().BeFalse();
    }

    [Fact]
    public void AMiddleSlashAnchorsAsALeadingOneDoes() {
        // "The pattern doc/frotz and /doc/frotz have the same effect in any .gitignore file."
        foreach (var line in new[] { "doc/frotz", "/doc/frotz" }) {
            File(line, "doc/frotz").Should().BeTrue(line);
            File(line, "a/doc/frotz").Should().BeFalse(line);
        }

        // "doc/frotz/ matches doc/frotz directory, but not a/doc/frotz directory; however frotz/
        // matches frotz and a/frotz that is a directory."
        Folder("doc/frotz/", "doc/frotz").Should().BeTrue();
        Folder("doc/frotz/", "a/doc/frotz").Should().BeFalse();
        Folder("frotz/", "frotz").Should().BeTrue();
        Folder("frotz/", "a/frotz").Should().BeTrue();
    }

    [Fact]
    public void AStarMatchesNoSlash() {
        // "foo/*" matches "foo/test.json" and "foo/bar", but not "foo/bar/hello.c".
        File("foo/*", "foo/test.json").Should().BeTrue();
        Folder("foo/*", "foo/bar").Should().BeTrue();
        File("foo/*", "foo/bar/hello.c").Should().BeFalse();
    }

    [Fact]
    public void LeadingDoubleStarsMatchInEveryFolder() {
        // "**/foo matches file or directory foo anywhere, the same as pattern foo."
        File("**/foo", "foo").Should().BeTrue();
        File("**/foo", "a/b/foo").Should().BeTrue();
        // "**/foo/bar matches file or directory bar anywhere that is directly under directory foo."
        File("**/foo/bar", "foo/bar").Should().BeTrue();
        File("**/foo/bar", "x/y/foo/bar").Should().BeTrue();
        File("**/foo/bar", "foo/x/bar").Should().BeFalse();
    }

    [Fact]
    public void TrailingDoubleStarsMatchEverythingInside() {
        // "abc/** matches all files inside directory abc ... with infinite depth."
        File("abc/**", "abc/x").Should().BeTrue();
        File("abc/**", "abc/x/y/z").Should().BeTrue();
        Folder("abc/**", "abc").Should().BeFalse();
        File("abc/**", "x/abc/y").Should().BeFalse();
    }

    [Fact]
    public void MiddleDoubleStarsMatchZeroOrMoreFolders() {
        // "a/**/b matches a/b, a/x/b, a/x/y/b and so on."
        File("a/**/b", "a/b").Should().BeTrue();
        File("a/**/b", "a/x/b").Should().BeTrue();
        File("a/**/b", "a/x/y/b").Should().BeTrue();
        File("a/**/b", "a/xb").Should().BeFalse();
    }

    [Fact]
    public void OtherStarRunsAreSingleStars() {
        File("a**b", "axxb").Should().BeTrue();
        File("a**b", "a/b").Should().BeFalse("stars not between slashes match no slash");
        File("x/a**", "x/abc").Should().BeTrue();
        File("x/a**", "x/a/b").Should().BeFalse();
    }

    [Fact]
    public void AQuestionMarkMatchesOneCharacterButASlash() {
        File("?.txt", "a.txt").Should().BeTrue();
        File("?.txt", "ab.txt").Should().BeFalse();
        File("a?b", "a/b").Should().BeFalse();
    }

    [Fact]
    public void SetsAndRangesMatchOneCharacter() {
        File("*.[oa]", "file.o").Should().BeTrue();
        File("*.[oa]", "lib.a").Should().BeTrue();
        File("*.[oa]", "lib.c").Should().BeFalse();
        File("file[0-9].txt", "file7.txt").Should().BeTrue();
        File("file[0-9].txt", "filex.txt").Should().BeFalse();
        File("file[!0-9].txt", "filex.txt").Should().BeTrue();
        File("file[^0-9].txt", "file7.txt").Should().BeFalse();
        File("[]a]", "]").Should().BeTrue("a ] first in a set is one of its characters");
        File("[a-]", "-").Should().BeTrue("a - last in a set is one of its characters");
        File("[[:digit:]]x", "5x").Should().BeTrue();
        File("[[:upper:]]x", "ax").Should().BeFalse();
        File("a[/]b", "a/b").Should().BeFalse("no set matches a slash in a path");
    }

    [Fact]
    public void AnUnclosedSetMatchesNothing() {
        File("a[b", "a[b").Should().BeFalse();
        File("[[:nonsense:]]", "a").Should().BeFalse();
    }

    [Fact]
    public void ABackslashMakesTheNextCharacterStandForItself() {
        File(@"\#notes", "#notes").Should().BeTrue("a leading # is escaped");
        File(@"\!important!.txt", "!important!.txt").Should().BeTrue("a leading ! is escaped");
        File(@"a\*b", "a*b").Should().BeTrue();
        File(@"a\*b", "axb").Should().BeFalse();
        File(@"a\?", "a?").Should().BeTrue();
        File(@"[\]]", "]").Should().BeTrue();
    }

    [Fact]
    public void IgnoresCaseOnlyWhenAsked() {
        var pattern = Pattern("*.TXT");

        pattern.Matches("notes.txt", isFolder: false, ignoreCase: false).Should().BeFalse();
        pattern.Matches("notes.txt", isFolder: false, ignoreCase: true).Should().BeTrue();
        Pattern("[A-C]x").Matches("bx", isFolder: false, ignoreCase: true).Should().BeTrue();
        Pattern("Build/").Matches("build", isFolder: true, ignoreCase: true).Should().BeTrue();
    }

    [Fact]
    public void WildMatchFollowsGitsOwnCases() {
        // From git's t/t3070-wildmatch.sh, with WM_PATHNAME.
        IgnorePattern.WildMatch("foo/**/bar", "foo/bar", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("foo/**/**/bar", "foo/b/a/z/bar", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("**/foo", "XXX/foo", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("*/foo", "bar/baz/foo", pathName: true, ignoreCase: false).Should().BeFalse();
        IgnorePattern.WildMatch("**/bar*", "deep/foo/bar/baz", pathName: true, ignoreCase: false).Should().BeFalse();
        IgnorePattern.WildMatch("**/bar/*", "deep/foo/bar/baz", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("**/bar/**", "deep/foo/bar/baz/x", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("*/bar/**", "deep/foo/bar/baz/x", pathName: true, ignoreCase: false).Should().BeFalse();
        IgnorePattern.WildMatch("-*-*-*-*-*-*-12-*-*-*-m-*-*-*", "-adobe-courier-bold-o-normal--12-120-75-75-m-70-iso8859-1",
            pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("*/*/*", "foo/bba/arr", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("*/*/*", "foo/bb/aa/rr", pathName: true, ignoreCase: false).Should().BeFalse();
        IgnorePattern.WildMatch("*X*i", "abcXdefXghi", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("*/*X*/*/*i", "ab/cXd/efXg/hi", pathName: true, ignoreCase: false).Should().BeTrue();
        IgnorePattern.WildMatch("**/*a*b*g*n*t", "abcd/abcdefg/abcdefghijk/abcdefghijklmnop.txt",
            pathName: true, ignoreCase: false).Should().BeTrue();
    }
}
