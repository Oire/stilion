using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Editing;
using Oire.Stilion.Ui;
using TextMateSharp.Grammars;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The font the editor's text is shown in: put on through <see cref="TextCtrl.SetStyles"/>, never the
/// control's own font, on all the text, on text typed into an empty editor or at the end, and on text
/// an undo brings back; changing it leaves editing alone and sets the tab stop again.
/// </summary>
public sealed class EditorFontTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>A font every Windows Stilion runs on has, other than the default.</summary>
    private static readonly EditorFont Courier = new("Courier New", 14);

    private const string Sample = "class Sample {\n    int sum = a + b; // a comment\n}";

    /// <summary>
    /// Shows an editor page filling a frame, in plain text when <paramref name="extension"/> is null,
    /// with the focus in its editor, runs <paramref name="body"/>, and destroys the frame.
    /// </summary>
    private static Task WithPage(string? extension, Action<EditorPage> body) => Gui.Run(() => {
        Frame frame = new(null, nameof(EditorFontTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            if (extension is not null) {
                page.SetLanguage(extension);
            }

            frame.ShowWithoutActivating();
            page.Editor.SetFocus();
            body(page);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>Writes <paramref name="text"/> at <paramref name="position"/> as typing does.</summary>
    private static void Type(TextCtrl editor, int position, string text) {
        editor.Select(position..position);
        editor.WriteText(text);
    }

    /// <summary>The font the editor shows the character at <paramref name="position"/> in.</summary>
    private static EditorFont FontAt(EditorPage page, int position) {
        var style = page.Editor.GetStyle(position)!;
        return new EditorFont(style.FaceName!, style.FontSize!.Value);
    }

    private static void ShouldAllBeIn(EditorPage page, EditorFont font) {
        for (var position = 0; position < page.Editor.LastPosition; position++) {
            FontAt(page, position).Should().Be(font, $"the character at {position} is in the editor's font");
        }
    }

    [Fact]
    public void ResolvesTheSettingsFontAndFallsBackWhenItsFaceIsMissing() {
        EditorFont.From(new EditorSettings { FontFace = "Fira Code", FontSize = 13 }, _ => true)
            .Should().Be(new EditorFont("Fira Code", 13));
        EditorFont.From(new EditorSettings { FontFace = "Fira Code", FontSize = 13 }, _ => false)
            .Should().Be(new EditorFont(EditorSettings.FallbackFontFace, 13));
    }

    /// <summary>The face text is shown in when the settings name <paramref name="faceName"/>.</summary>
    private static string FaceShownFor(string faceName) =>
        EditorFont.From(new EditorSettings { FontFace = faceName }).FaceName;

    [Fact]
    public Task FindsInstalledFaces() => Gui.Run(() => {
        FaceShownFor("Consolas").Should().Be("Consolas", "Windows has had it since Vista");
        FaceShownFor("consolas").Should().Be("consolas", "Windows ignores the case");
        FaceShownFor("No Such Face Anywhere").Should().Be(EditorSettings.FallbackFontFace);
        FaceShownFor(String.Empty).Should().Be(EditorSettings.FallbackFontFace);
        EditorFont.Default.FaceName.Should().BeOneOf(EditorSettings.DefaultFontFace, EditorSettings.FallbackFontFace);
    });

    [Fact]
    public Task ShowsTextInTheDefaultFont() => WithPage(".cs", page => {
        page.ShowText(Sample, ".cs");

        page.TextFont.Should().Be(EditorFont.Default);
        ShouldAllBeIn(page, EditorFont.Default);
    });

    [Theory]
    [InlineData(".cs")]
    [InlineData(null)]
    public Task TextTypedIntoAnEmptyEditorOrAtTheEndTakesTheFont(string? extension) => WithPage(extension, page => {
        page.TextFont = Courier;

        Type(page.Editor, 0, "x");
        Type(page.Editor, 1, "\n");
        Type(page.Editor, 2, "y");

        page.Editor.Value.Should().Be("x\ny");
        ShouldAllBeIn(page, Courier);
    });

    [Fact]
    public Task ChangingTheFontPutsItOnAllTheTextAndLeavesEditingAlone() => WithPage(".cs", page => {
        page.ShowText(Sample, ".cs");
        var editor = page.Editor;
        Type(editor, 6, "Big");
        editor.Select(2..12);
        List<string> changes = [];
        editor.TextChanged += (_, e) => {
            e.Skip();
            changes.Add(editor.Value);
        };

        page.TextFont = Courier;

        ShouldAllBeIn(page, Courier);
        editor.Value.Should().Be(Sample.Insert(6, "Big"));
        editor.SelectionStart.Should().Be(2);
        editor.SelectionLength.Should().Be(10);
        editor.IsModified.Should().BeTrue();
        changes.Should().BeEmpty("a font is no edit");
        editor.Undo();
        editor.Value.Should().Be(Sample, "only the typing is undone, never the font");
        editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task ChangingTheFontKeepsAnUnmodifiedEditorUnmodified() => WithPage(".cs", page => {
        page.ShowText(Sample, ".cs");

        page.TextFont = Courier;

        page.Editor.IsModified.Should().BeFalse();
        page.Editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task ChangingTheFontSetsTheTabStopInIt() => WithPage(".cs", page => {
        page.ShowText("\tx", ".cs");
        var before = TabStopReader.ReadWidth(page);

        page.TextFont = Courier;

        TabStopReader.ReadWidth(page).Should().BeCloseTo(TabStopReader.WidthOf(page, 4), TabStopReader.Tolerance);
        TabStopReader.ReadWidth(page).Should().BeGreaterThan(before + TabStopReader.Tolerance, "a bigger font has wider spaces");
    });

    [Fact]
    public Task TextAnUndoBringsBackAfterTheFontChangedIsInTheNewFont() => WithPage(".cs", page => {
        page.ShowText(Sample, ".cs");
        var editor = page.Editor;
        const string Comment = " // a comment";
        var start = editor.Value.IndexOf(Comment, StringComparison.Ordinal);
        editor.Remove(start..(start + Comment.Length));

        page.TextFont = Courier;
        page.Undo();

        editor.Value.Should().Be(Sample);
        ShouldAllBeIn(page, Courier);
    });
}
