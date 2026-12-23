using System.IO.Compression;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services.Configuration;

namespace Oire.Stilion.Tests.Coloring;

/// <summary>
/// Importing VS Code color themes: a theme file, comments, trailing commas and includes allowed, and
/// the themes of a <c>.vsix</c> package, into the themes folder, where the catalog lists them; and a
/// file that can't be imported says why in one sentence.
/// </summary>
public sealed class ThemeImporterTests: IDisposable {
    private static readonly GrammarCatalog Grammars = new();

    private static readonly SystemTheme Light = new(SystemThemeKind.Light, 0x000000, 0xFFFFFF);

    private static readonly string[] KeywordScopes = ["source.cs", "keyword.control.flow.return.cs"];
    private static readonly string[] CommentScopes = ["source.cs", "comment.line.double-slash.cs"];
    private static readonly string[] StringScopes = ["source.cs", "string.quoted.double.cs"];

    /// <summary>
    /// A theme as VS Code's own are written: comments, a trailing comma, a scope list as a string
    /// with commas and as an array, and colors and settings Stilion doesn't read.
    /// </summary>
    private const string BaseTheme = """
        // The theme the others build on.
        {
          "name": "Base",
          "type": "dark",
          "colors": {
            "editor.background": "#102030",
            "editor.foreground": "#E0E0E0",
            "editorCursor.foreground": null,
            "focusBorder": "#00000000", // Unused.
          },
          "tokenColors": [
            { "scope": "comment, punctuation.definition.comment", "settings": { "foreground": "#00FF00", "fontStyle": "italic" } },
            { "scope": ["keyword", "storage"], "settings": { "foreground": "#0000FF" } },
            { "scope": "string", "settings": { "foreground": "#808080" } },
            { "name": "No settings", "scope": "variable" },
          ],
          "semanticHighlighting": true,
        }
        """;

    /// <summary>Includes <see cref="BaseTheme"/> and colors keywords red.</summary>
    private const string MiddleTheme = """
        {
          /* Block comments too. */
          "include": "./base.json",
          "tokenColors": [
            { "scope": "keyword", "settings": { "foreground": "#FF0000", }, },
          ],
        }
        """;

    /// <summary>Includes <see cref="MiddleTheme"/>, from a folder below, and names the theme.</summary>
    private const string TopTheme = """
        {
          "name": "My Theme",
          "include": "../themes/middle.json",
          "colors": { "editor.foreground": "#FFFFFF" },
        }
        """;

    /// <summary>A folder of the test's own: its files, and below them the themes folder.</summary>
    private readonly string folder = Path.Combine(Path.GetTempPath(), "ThemeImporterTests", Guid.NewGuid().ToString("N"));

    public ThemeImporterTests() {
        Directory.CreateDirectory(ThemesFolder);
        Directory.CreateDirectory(Path.Combine(folder, "themes"));
        Directory.CreateDirectory(Path.Combine(folder, "top"));
    }

    private string ThemesFolder => Path.Combine(folder, "imported");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/>, under the test's folder; returns its path.</summary>
    private string Write(string name, string text) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Writes a <c>.vsix</c> package holding <paramref name="files"/>, each by its path in the archive.</summary>
    private string WritePackage(string name, params (string Path, string Text)[] files) {
        var path = Path.Combine(folder, name);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entryPath, text) in files) {
            using var stream = archive.CreateEntry(entryPath).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }

        return path;
    }

    private ThemeCatalog NewCatalog() => new(Grammars, ThemesFolder);

    /// <summary>The colors of the theme named <paramref name="name"/>, as the editor would show them.</summary>
    private static ThemeColors Fixed(ThemeCatalog catalog, string name) =>
        catalog.Choose(new AppearanceSettings { ThemeMode = ThemeMode.Fixed, FixedTheme = name }, Light);

    /// <summary>What importing <paramref name="path"/> says, as the user is told it.</summary>
    private string ImportFailure(string path) {
        var catalog = NewCatalog();
        var import = () => catalog.Import(path);
        return import.Should().Throw<InvalidDataException>().Which.Message;
    }

    [Fact]
    public void ImportsAThemeWithCommentsTrailingCommasAndAChainOfIncludes() {
        Write(Path.Combine("themes", "base.json"), BaseTheme);
        Write(Path.Combine("themes", "middle.json"), MiddleTheme);
        var top = Write(Path.Combine("top", "top.json"), TopTheme);
        var catalog = NewCatalog();

        var names = catalog.Import(top);

        names.Should().Equal("My Theme");
        File.Exists(Path.Combine(ThemesFolder, "My Theme.json")).Should().BeTrue();
        catalog.Find("My Theme")!.IsImported.Should().BeTrue();
        var colors = Fixed(catalog, "My Theme");
        colors.DefaultBackground.Should().Be(0x302010, "the background comes from the theme two includes down");
        colors.DefaultForeground.Should().Be(0xFFFFFF, "the top theme's own colors win");
        colors.GetColor(KeywordScopes).Should().Be(0x0000FF, "the middle theme's red keyword wins over the base's blue");
        colors.GetColor(CommentScopes).Should().Be(0x00FF00);
        colors.GetColor(StringScopes).Should().Be(0x808080);
    }

    [Fact]
    public void NamesAThemeWithNoNameAfterItsFile() {
        var path = Write("Plain Colors.json", """{ "colors": { "editor.background": "#FFFFFF" } }""");

        NewCatalog().Import(path).Should().Equal("Plain Colors");
    }

    [Fact]
    public void ReplacesAThemeImportedBeforeUnderTheSameName() {
        var path = Write("theme.json", """{ "name": "Again", "colors": { "editor.background": "#000001" } }""");
        var catalog = NewCatalog();
        catalog.Import(path);
        Fixed(catalog, "Again").DefaultBackground.Should().Be(0x010000);

        File.WriteAllText(path, """{ "name": "Again", "colors": { "editor.background": "#000002" } }""");
        catalog.Import(path);

        Fixed(catalog, "Again").DefaultBackground.Should().Be(0x020000);
        catalog.Themes.Count(theme => theme.Name == "Again").Should().Be(1);
        NewCatalog().Find("Again").Should().NotBeNull("the theme stays imported for the next start");
    }

    [Fact]
    public void RefusesAThemeThatIncludesItself() {
        Write("a.json", """{ "include": "./b.json" }""");
        var b = Write("b.json", """{ "include": "./a.json", "colors": {} }""");

        ImportFailure(b).Should().Be("b.json includes itself.");
        Directory.EnumerateFiles(ThemesFolder).Should().BeEmpty("nothing is written");
    }

    [Fact]
    public void RefusesAThemeThatIncludesAFileThatIsNotThere() {
        var path = Write("lonely.json", """{ "include": "./missing.json", "colors": {} }""");

        ImportFailure(path).Should().Be("lonely.json includes ./missing.json, which isn't there.");
    }

    [Theory]
    [InlineData("""{ "hello": "world" }""")]
    [InlineData("""[ 1, 2, 3 ]""")]
    [InlineData("Not JSON at all.")]
    [InlineData("""{ "colors": {}, "tokenColors": [] }""")]
    public void RefusesAFileThatIsNotATheme(string text) {
        var path = Write("notes.json", text);

        ImportFailure(path).Should().Be("notes.json isn't a VS Code color theme.");
        Directory.EnumerateFiles(ThemesFolder).Should().BeEmpty();
    }

    [Fact]
    public void RefusesAThemeNamedAsABundledOneIs() {
        var path = Write("copy.json", """{ "name": "dark+", "colors": { "editor.background": "#000000" } }""");

        ImportFailure(path).Should().Be("Stilion has a theme named dark+ already.");
    }

    [Fact]
    public void ImportsEveryThemeAPackageContributesByItsLabel() {
        var path = WritePackage(
            "night-and-day.vsix",
            ("extension/package.json", """
                {
                  "name": "night-and-day",
                  // VS Code's manifests allow comments too.
                  "contributes": {
                    "themes": [
                      { "label": "Night", "uiTheme": "vs-dark", "path": "./themes/night.json" },
                      { "label": "Day", "uiTheme": "vs", "path": "./themes/day.json" },
                    ]
                  }
                }
                """),
            ("extension/themes/night.json", """{ "name": "night-theme", "include": "./shared/base.json", "colors": { "editor.background": "#000000" } }"""),
            ("extension/themes/shared/base.json", BaseTheme),
            ("extension/themes/day.json", """{ "colors": { "editor.background": "#FFFFFF" }, "tokenColors": [] }""")
        );
        var catalog = NewCatalog();

        var names = catalog.Import(path);

        names.Should().Equal("Night", "Day");
        var night = Fixed(catalog, "Night");
        night.DefaultBackground.Should().Be(0x000000);
        night.GetColor(CommentScopes).Should().Be(0x00FF00, "the include is found inside the package");
        Fixed(catalog, "Day").DefaultBackground.Should().Be(0xFFFFFF);
    }

    [Fact]
    public void WritesThemesWhoseNamesMakeTheSameFileNameToFilesOfTheirOwn() {
        var path = WritePackage(
            "slashes.vsix",
            ("extension/package.json", """{ "contributes": { "themes": [ { "label": "A/B", "path": "one.json" }, { "label": "A:B", "path": "two.json" } ] } }"""),
            ("extension/one.json", """{ "colors": { "editor.background": "#111111" } }"""),
            ("extension/two.json", """{ "colors": { "editor.background": "#222222" } }""")
        );
        var catalog = NewCatalog();

        catalog.Import(path).Should().Equal("A/B", "A:B");

        Directory.EnumerateFiles(ThemesFolder).Select(Path.GetFileName).Should().BeEquivalentTo("A_B.json", "A_B-2.json");
        Fixed(catalog, "A/B").DefaultBackground.Should().Be(0x111111);
        Fixed(catalog, "A:B").DefaultBackground.Should().Be(0x222222);
    }

    [Fact]
    public void RefusesAPackageWithTwoThemesOfOneName() {
        var path = WritePackage(
            "twice.vsix",
            ("extension/package.json", """{ "contributes": { "themes": [ { "label": "Night", "path": "one.json" }, { "label": "night", "path": "two.json" } ] } }"""),
            ("extension/one.json", """{ "colors": { "editor.background": "#111111" } }"""),
            ("extension/two.json", """{ "colors": { "editor.background": "#222222" } }""")
        );

        ImportFailure(path).Should().Be("twice.vsix has two themes named Night.");
        Directory.EnumerateFiles(ThemesFolder).Should().BeEmpty();
    }

    [Fact]
    public void RefusesAPackageWithNoThemes() {
        var path = WritePackage("grammar-only.vsix", ("extension/package.json", """{ "contributes": { "grammars": [] } }"""));

        ImportFailure(path).Should().Be("grammar-only.vsix has no color themes.");
    }

    [Fact]
    public void RefusesAPackageThatIsNotAnExtension() {
        var notZip = Write("fake.vsix", "This isn't a zip archive.");
        var noManifest = WritePackage("empty.vsix", ("readme.txt", "Nothing here."));

        ImportFailure(notZip).Should().Be("fake.vsix isn't a VS Code extension.");
        ImportFailure(noManifest).Should().Be("empty.vsix isn't a VS Code extension.");
    }

    [Fact]
    public void ImportsNothingOfAPackageWithOneBadTheme() {
        var path = WritePackage(
            "half.vsix",
            ("extension/package.json", """{ "contributes": { "themes": [ { "label": "Good", "path": "good.json" }, { "label": "Bad", "path": "bad.json" } ] } }"""),
            ("extension/good.json", """{ "colors": { "editor.background": "#FFFFFF" } }"""),
            ("extension/bad.json", "not a theme")
        );

        ImportFailure(path).Should().Be("bad.json isn't a VS Code color theme.");
        Directory.EnumerateFiles(ThemesFolder).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Night Owl", "Night Owl.json")]
    [InlineData("A/B: C?", "A_B_ C_.json")]
    [InlineData("Dots...", "Dots.json")]
    [InlineData("Con", "_Con.json")]
    [InlineData("aux.dark", "_aux.dark.json")]
    [InlineData("Console", "Console.json")]
    [InlineData("...", "theme.json")]
    public void NamesEachThemeFileAfterItsTheme(string name, string fileName) =>
        ThemeImporter.FileNameOf(name).Should().Be(fileName);

    [Theory]
    [InlineData("./themes/dark.json", "themes/dark.json")]
    [InlineData("themes\\..\\dark.json", "dark.json")]
    [InlineData("../outside.json", null)]
    public void FindsPathsInsideAPackage(string path, string? normalized) =>
        VsixPackage.Normalize(path).Should().Be(normalized);
}
