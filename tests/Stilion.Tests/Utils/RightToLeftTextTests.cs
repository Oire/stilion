using AwesomeAssertions;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Utils;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Tests.Utils;

/// <summary>
/// The marks that keep a name's punctuation on its side in a right-to-left interface: where they go, where they
/// don't, and never in a left-to-right one. In what follows <c>&lt;</c> and <c>&gt;</c> stand for them.
/// </summary>
public sealed class RightToLeftTextTests {
    [Theory]
    [InlineData(".gitignore", "<.gitignore")]
    [InlineData("C#", "C#>")]
    [InlineData("*.gitattributes", "<*.gitattributes")]
    [InlineData("notes (1)", "notes (1)>")]
    [InlineData("[x]", "<[x]>")]
    [InlineData("3024 Night", "<3024 Night")]
    [InlineData(@"C:\", @"C:\>")]
    [InlineData("{", "<{>")]
    // What holds its place already, and what isn't left to right.
    [InlineData("notes.txt", "notes.txt")]
    [InlineData("C++11", "C++11")]
    [InlineData("2026", "2026")]
    [InlineData("10:30", "10:30")]
    [InlineData("קובץ.txt", "קובץ.txt")]
    [InlineData("הקובץ C# נמחק.", "הקובץ C# נמחק.")]
    [InlineData("", "")]
    public Task MarksTheEndsThatNeedIt(string text, string expected) => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");

        var shown = RightToLeftText.Show(text);

        shown.Should().Be(expected.Replace("<", "\u200E", StringComparison.Ordinal).Replace(">", "\u200E", StringComparison.Ordinal));
        RightToLeftText.Show(shown).Should().Be(shown, "a mark is put once");
        RightToLeftText.Remove(shown).Should().Be(text);
    });

    [Fact]
    public Task ASentenceKeepsEachNameInOnePiece() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");

        _("{0} was deleted.", ".gitignore").Should().Be("הפריט \u200E.gitignore נמחק.");
        _n("{0} language. {1} selected.", "{0} languages. {1} selected.", 3, 3, "C#").Should().Be("3 שפות. נבחרה C#\u200E.");
        _p("two sentences", "{0} {1}", "הוחלף.", "שורה 1: x").Should().Be("הוחלף. שורה 1: x", "sentences have no mark");
        RightToLeftText.Join(["C#", "F#", "קובץ"]).Should().Be("C#\u200E, F#\u200E, קובץ");
    });

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("ru")]
    public Task ALeftToRightInterfaceHasNoMark(string language) => Gui.Run(() => {
        using InterfaceLanguageScope scope = new(language);

        RightToLeftText.IsOn.Should().BeFalse();
        RightToLeftText.Show(".gitignore").Should().Be(".gitignore");
        RightToLeftText.Join([".gitignore", "C#"]).Should().Be(".gitignore, C#");
        RightToLeftText.Remove("a\u200Eb").Should().Be("a\u200Eb", "text is given back as it is");
        _("{0} was deleted.", ".gitignore").Should().NotContain("\u200E");
    });
}
