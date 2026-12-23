using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Tests.Services;
using TextMateSharp.Grammars;

namespace Oire.Stilion.Tests.Coloring;

/// <summary>
/// Importing the languages of VS Code extensions into the grammars folder, where the catalog lists
/// them before the bundled ones; what can't be imported says why in one sentence and writes nothing;
/// what's imported is read again at start, and removed.
/// </summary>
public sealed class GrammarImporterTests: IDisposable {
    private static readonly ThemeColors LightPlus = new GrammarCatalog().LoadTheme(ThemeName.LightPlus);

    /// <summary>Light+'s control keyword purple, <c>#AF00DB</c>.</summary>
    private const string ControlPurple = "#AF00DB";

    /// <summary>Light+'s comment green, <c>#008000</c>.</summary>
    private const string CommentGreen = "#008000";

    /// <summary>A folder of the test's own: its packages, and below them the grammars folder.</summary>
    private readonly string folder = Path.Combine(Path.GetTempPath(), "GrammarImporterTests", Guid.NewGuid().ToString("N"));

    public GrammarImporterTests() => Directory.CreateDirectory(GrammarsFolder);

    private string GrammarsFolder => Path.Combine(folder, "grammars");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string PackagePath(string name) => Path.Combine(folder, name);

    private GrammarCatalog NewCatalog(Serilog.ILogger? logger = null) => new(GrammarsFolder, logger);

    /// <summary>The folders and files in the grammars folder, relative to it.</summary>
    private string[] Imported() =>
        [.. Directory.EnumerateFileSystemEntries(GrammarsFolder, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(GrammarsFolder, path))
            .Order(StringComparer.Ordinal)];

    /// <summary>What importing <paramref name="path"/> says, as the user is told it; nothing is written.</summary>
    private string ImportFailure(string path) {
        var catalog = NewCatalog();
        var count = catalog.Languages.Count;
        var import = () => catalog.Import(path);

        var message = import.Should().Throw<InvalidDataException>().Which.Message;
        Imported().Should().BeEmpty("nothing of the extension is written");
        catalog.Languages.Should().HaveCount(count);
        return message;
    }

    /// <summary>The color Light+ gives <paramref name="word"/> on <paramref name="line"/>, a file named <paramref name="fileName"/>'s.</summary>
    private static int ColorOf(GrammarCatalog catalog, string fileName, string line, string word) {
        var language = catalog.FindLanguage(fileName);
        language.Should().NotBeNull($"a language takes {fileName}");
        var grammar = catalog.LoadGrammar(language!);
        grammar.Should().NotBeNull();
        LineTokenizer tokenizer = new(grammar!, LightPlus);
        tokenizer.Load(line);
        var position = line.IndexOf(word, StringComparison.Ordinal);
        return tokenizer.GetLineRuns(0).Single(run => run.Start <= position && position < run.Start + run.Length).Color;
    }

    private static int Color(string hex) {
        ThemeColors.TryParseColor(hex, out var color).Should().BeTrue();
        return color;
    }

    /// <summary>The scopes of the tokens of <paramref name="line"/>, a file named <paramref name="fileName"/>'s.</summary>
    private static IEnumerable<string> ScopesOf(GrammarCatalog catalog, string fileName, string line) =>
        catalog.FindGrammar(fileName)!.TokenizeLine(line, null, TimeSpan.FromSeconds(10)).Tokens.SelectMany(token => token.Scopes);

    [Fact]
    public void ImportsALanguageAndColorsAFileOfItsExtension() {
        var catalog = NewCatalog();
        catalog.FindLanguage("song.punk").Should().BeNull();

        var names = catalog.Import(TestPackage.WritePunk(PackagePath("punk.vsix")));

        names.Should().Equal("Punk");
        var punk = catalog.FindLanguage("song.punk");
        punk.Should().Be(new CodeLanguage("punk", "Punk", "source.punk", Path.Combine(GrammarsFolder, "oire.punk")));
        punk!.IsImported.Should().BeTrue();
        catalog.FindLanguage("Punkfile").Should().Be(punk, "the extension's file names come too");
        catalog.Languages.Should().Contain(punk);
        ColorOf(catalog, "song.punk", "riff loud # the end", "riff").Should().Be(Color(ControlPurple));
        ColorOf(catalog, "song.punk", "riff loud # the end", "the end").Should().Be(Color(CommentGreen));
        Imported().Should().Equal("oire.punk", Path.Combine("oire.punk", "package.json"), Path.Combine("oire.punk", "source.punk.tmLanguage.json"));
    }

    [Fact]
    public void WritesEachGrammarAsStrictJsonWithTheManifestsScope() {
        TestPackage.Write(
            PackagePath("punk.vsix"),
            ("extension/package.json", TestPackage.PunkManifest),
            // A scope of its own in the file, which VS Code doesn't read either.
            ("extension/syntaxes/punk.tmLanguage.json", TestPackage.PunkGrammar.Replace("\"scopeName\": \"source.punk\"", "\"scopeName\": \"source.other\"", StringComparison.Ordinal))
        );

        NewCatalog().Import(PackagePath("punk.vsix"));

        var json = File.ReadAllText(Path.Combine(GrammarsFolder, "oire.punk", "source.punk.tmLanguage.json"));
        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("scopeName").GetString().Should().Be("source.punk");
        document.RootElement.GetProperty("patterns").GetArrayLength().Should().Be(2);
        json.Should().NotContain("//", "comments are gone");
        ColorOf(NewCatalog(), "song.punk", "chord", "chord").Should().Be(Color(ControlPurple));
    }

    [Fact]
    public void ReadsTheImportedLanguagesAgainAtStart() {
        NewCatalog().Import(TestPackage.WritePunk(PackagePath("punk.vsix")));

        var catalog = NewCatalog();

        catalog.FindLanguage("song.punk")!.IsImported.Should().BeTrue();
        ColorOf(catalog, "song.punk", "riff", "riff").Should().Be(Color(ControlPurple));
    }

    [Fact]
    public void ImportsAGrammarWrittenAsAPropertyList() {
        const string Plist = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>name</key><string>Punk</string>
              <key>scopeName</key><string>source.punk</string>
              <key>patterns</key>
              <array>
                <dict><key>match</key><string>\b(riff|chord)\b</string><key>name</key><string>keyword.control.punk</string></dict>
              </array>
            </dict>
            </plist>
            """;
        TestPackage.Write(
            PackagePath("punk.vsix"),
            ("extension/package.json", TestPackage.PunkManifest.Replace("punk.tmLanguage.json", "Punk.tmLanguage", StringComparison.Ordinal)),
            ("extension/syntaxes/Punk.tmLanguage", Plist)
        );
        var catalog = NewCatalog();

        catalog.Import(PackagePath("punk.vsix")).Should().Equal("Punk");

        ColorOf(catalog, "song.punk", "riff", "riff").Should().Be(Color(ControlPurple));
    }

    [Fact]
    public void AnExtensionWithNoGrammarsSaysSo() {
        TestPackage.Write(
            PackagePath("snippets.vsix"),
            ("extension/package.json", """{ "contributes": { "languages": [ { "id": "punk", "extensions": [".punk"] } ] } }""")
        );

        ImportFailure(PackagePath("snippets.vsix")).Should().Be("snippets.vsix has no grammars.");
    }

    [Fact]
    public void AnExtensionWhoseGrammarsColorNoLanguageSaysSo() {
        TestPackage.Write(
            PackagePath("injection.vsix"),
            ("extension/package.json", """{ "contributes": { "grammars": [ { "scopeName": "todo.injection", "path": "./todo.json", "injectTo": ["source.cs"] } ] } }"""),
            ("extension/todo.json", """{ "scopeName": "todo.injection", "injectionSelector": "L:comment", "patterns": [] }""")
        );

        ImportFailure(PackagePath("injection.vsix")).Should().Be("injection.vsix has no language with a grammar.");
    }

    [Fact]
    public void ABrokenGrammarSaysSoAndImportsNothing() {
        TestPackage.Write(
            PackagePath("broken.vsix"),
            ("extension/package.json", TestPackage.PunkManifest),
            ("extension/syntaxes/punk.tmLanguage.json", """{ "scopeName": "source.punk", "patterns": [ { "match": "(riff", "name": "keyword.punk" } ] }""")
        );

        ImportFailure(PackagePath("broken.vsix")).Should().Be("Stilion couldn't load the grammar punk.tmLanguage.json in broken.vsix.");
    }

    [Fact]
    public void AGrammarThatIsNoGrammarSaysSo() {
        TestPackage.Write(
            PackagePath("notes.vsix"),
            ("extension/package.json", TestPackage.PunkManifest),
            ("extension/syntaxes/punk.tmLanguage.json", """{ "todo": "buy milk" }""")
        );

        ImportFailure(PackagePath("notes.vsix")).Should().Be("punk.tmLanguage.json isn't a TextMate grammar.");
    }

    [Fact]
    public void AGrammarInYamlSaysStilionDoesNotReadIt() {
        TestPackage.Write(
            PackagePath("yaml.vsix"),
            ("extension/package.json", TestPackage.PunkManifest.Replace("punk.tmLanguage.json", "punk.tmLanguage.yaml", StringComparison.Ordinal)),
            ("extension/syntaxes/punk.tmLanguage.yaml", "scopeName: source.punk\npatterns: []\n")
        );

        ImportFailure(PackagePath("yaml.vsix")).Should().Be("Stilion reads grammars in JSON or as property lists, and punk.tmLanguage.yaml is neither.");
    }

    [Fact]
    public void AGrammarThePackageDoesNotHoldSaysSo() {
        TestPackage.Write(PackagePath("empty.vsix"), ("extension/package.json", TestPackage.PunkManifest));

        ImportFailure(PackagePath("empty.vsix")).Should().Be("empty.vsix lists a grammar that isn't in it: ./syntaxes/punk.tmLanguage.json.");
    }

    [Theory]
    [InlineData("../../outside.json")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("..\\outside.json")]
    public void AGrammarPathLeadingOutOfTheExtensionReadsNothing(string grammarPath) {
        // Beside the package, where a path that escapes would find it.
        File.WriteAllText(Path.Combine(folder, "outside.json"), TestPackage.PunkGrammar);
        TestPackage.Write(
            PackagePath("escape.vsix"),
            ("extension/package.json", TestPackage.PunkManifest.Replace("./syntaxes/punk.tmLanguage.json", grammarPath.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal)),
            ("outside.json", TestPackage.PunkGrammar)
        );

        ImportFailure(PackagePath("escape.vsix")).Should().StartWith("escape.vsix lists a grammar that isn't in it");
    }

    [Fact]
    public void AGrammarTooLargeSaysSo() {
        var large = new string(' ', (int)GrammarImporter.MaxGrammarLength) + TestPackage.PunkGrammar;
        TestPackage.Write(
            PackagePath("large.vsix"),
            ("extension/package.json", TestPackage.PunkManifest),
            ("extension/syntaxes/punk.tmLanguage.json", large)
        );

        ImportFailure(PackagePath("large.vsix")).Should().Be("punk.tmLanguage.json is too large to import.");
    }

    [Fact]
    public void AFileThatIsNoExtensionSaysSo() {
        File.WriteAllText(PackagePath("notes.vsix"), "Not a zip archive.");

        ImportFailure(PackagePath("notes.vsix")).Should().Be("notes.vsix isn't a VS Code extension.");
    }

    [Fact]
    public void AnImportedLanguageTakesItsExtensionsOverFromABundledOne() {
        var catalog = NewCatalog();
        catalog.FindLanguage("build.toml")!.Id.Should().Be("toml");
        TestPackage.Write(
            PackagePath("punk.vsix"),
            ("extension/package.json", TestPackage.PunkManifest.Replace("[\".punk\"]", "[\".punk\", \".toml\"]", StringComparison.Ordinal)),
            ("extension/syntaxes/punk.tmLanguage.json", TestPackage.PunkGrammar)
        );

        catalog.Import(PackagePath("punk.vsix"));

        catalog.FindLanguage("build.toml")!.Id.Should().Be("punk", "the user chose it");
        catalog.FindLanguageById("toml")!.IsImported.Should().BeFalse("TOML is still listed, for Change Language");
        ColorOf(catalog, "build.toml", "riff", "riff").Should().Be(Color(ControlPurple));
    }

    [Fact]
    public void AGrammarForABundledLanguageTakesItsPlaceWithItsNameAndExtensions() {
        // As an extension that brings another grammar for a language VS Code knows already.
        TestPackage.Write(
            PackagePath("toml.vsix"),
            ("extension/package.json", """{ "name": "better-toml", "contributes": { "grammars": [ { "language": "toml", "scopeName": "source.punk", "path": "./punk.json" } ] } }"""),
            ("extension/punk.json", TestPackage.PunkGrammar)
        );
        var catalog = NewCatalog();

        catalog.Import(PackagePath("toml.vsix")).Should().Equal("TOML");

        var toml = catalog.FindLanguageById("toml")!;
        toml.Should().Be(new CodeLanguage("toml", "TOML", "source.punk", Path.Combine(GrammarsFolder, "better-toml")));
        catalog.FindLanguage("build.toml").Should().Be(toml);
        catalog.FindLanguage("Cargo.lock").Should().Be(toml, "the bundled language's file names come with it");
        catalog.Languages.Count(language => language.Id == "toml").Should().Be(1);
    }

    [Fact]
    public void ImportingAgainReplacesTheExtension() {
        var catalog = NewCatalog();
        catalog.Import(TestPackage.WritePunk(PackagePath("punk.vsix")));
        TestPackage.Write(
            PackagePath("punk2.vsix"),
            ("extension/package.json", TestPackage.PunkManifest.Replace("[\"Punk\", \"punk\"]", "[\"Punk Rock\"]", StringComparison.Ordinal)),
            ("extension/syntaxes/punk.tmLanguage.json", TestPackage.PunkGrammar)
        );

        catalog.Import(PackagePath("punk2.vsix")).Should().Equal("Punk Rock");

        catalog.FindLanguage("song.punk")!.Name.Should().Be("Punk Rock");
        catalog.Languages.Count(language => language.Id == "punk").Should().Be(1);
        Directory.EnumerateDirectories(GrammarsFolder).Select(Path.GetFileName).Should().Equal("oire.punk");
    }

    [Fact]
    public void ResolvesIncludesAndInjectionsBetweenAnExtensionsGrammars() {
        TestPackage.Write(
            PackagePath("punk.vsix"),
            ("extension/package.json", """
                {
                  "publisher": "oire", "name": "punk",
                  "contributes": {
                    "languages": [ { "id": "punk", "aliases": ["Punk"], "extensions": [".punk"] } ],
                    "grammars": [
                      { "language": "punk", "scopeName": "source.punk", "path": "./punk.json", "embeddedLanguages": { "meta.embedded.lyrics": "lyrics" } },
                      { "scopeName": "text.lyrics", "path": "./lyrics.json" },
                      { "scopeName": "punk.todo", "path": "./todo.json", "injectTo": ["source.punk"] }
                    ]
                  }
                }
                """),
            ("extension/punk.json", """{ "scopeName": "source.punk", "patterns": [ { "begin": "\"", "end": "\"", "name": "meta.embedded.lyrics", "patterns": [ { "include": "text.lyrics" } ] } ] }"""),
            ("extension/lyrics.json", """{ "scopeName": "text.lyrics", "patterns": [ { "match": "\\bla\\b", "name": "keyword.control.lyrics" } ] }"""),
            ("extension/todo.json", """{ "scopeName": "punk.todo", "injectionSelector": "L:source.punk", "patterns": [ { "match": "TODO", "name": "keyword.other.todo.punk" } ] }""")
        );
        var catalog = NewCatalog();

        catalog.Import(PackagePath("punk.vsix")).Should().Equal("Punk");

        ScopesOf(catalog, "song.punk", "\"la la\" TODO").Should().Contain("keyword.control.lyrics").And.Contain("keyword.other.todo.punk");
        ScopesOf(NewCatalog(), "song.punk", "\"la\" TODO").Should().Contain("keyword.control.lyrics").And.Contain("keyword.other.todo.punk");
        catalog.Languages.Should().NotContain(language => language.Scope == "text.lyrics", "a grammar of no language isn't listed");
    }

    [Fact]
    public void RemoveDeletesTheExtensionAndTheBundledLanguageComesBack() {
        var catalog = NewCatalog();
        TestPackage.Write(
            PackagePath("punk.vsix"),
            ("extension/package.json", TestPackage.PunkManifest.Replace("[\".punk\"]", "[\".punk\", \".toml\"]", StringComparison.Ordinal)),
            ("extension/syntaxes/punk.tmLanguage.json", TestPackage.PunkGrammar)
        );
        catalog.Import(PackagePath("punk.vsix"));
        var punk = catalog.FindLanguageById("punk")!;

        catalog.Remove(punk);

        Imported().Should().BeEmpty();
        catalog.FindLanguageById("punk").Should().BeNull();
        catalog.FindLanguage("song.punk").Should().BeNull();
        catalog.FindLanguage("build.toml")!.Id.Should().Be("toml");
        catalog.LoadGrammar(catalog.FindLanguage("build.toml")!)!.GetScopeName().Should().Be("source.toml");
        NewCatalog().FindLanguageById("punk").Should().BeNull();
    }

    [Fact]
    public void RemoveRefusesABundledLanguage() {
        var catalog = NewCatalog();
        var remove = () => catalog.Remove(catalog.FindLanguageById("toml")!);
        var outside = () => catalog.Remove(new CodeLanguage("punk", "Punk", "source.punk", folder));

        remove.Should().Throw<ArgumentException>();
        outside.Should().Throw<ArgumentException>("only a folder in the grammars folder is deleted");
        Directory.Exists(folder).Should().BeTrue();
    }

    [Fact]
    public void AnExtensionThatCanNotBeReadAtStartIsLoggedAndLeftOut() {
        NewCatalog().Import(TestPackage.WritePunk(PackagePath("punk.vsix")));
        var broken = Path.Combine(GrammarsFolder, "broken");
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "package.json"), "{ not json");
        var (logger, sink) = CollectingSink.CreateLogger();

        var catalog = NewCatalog(logger);

        catalog.FindLanguage("song.punk").Should().NotBeNull("the other extension is read");
        sink.Events.Should().Contain(logEvent => logEvent.MessageTemplate.Text.Contains("left out", StringComparison.Ordinal));
    }

    [Fact]
    public void AGrammarThatFailsToLoadIsLoggedAndColorsNothing() {
        NewCatalog().Import(TestPackage.WritePunk(PackagePath("punk.vsix")));
        File.WriteAllText(Path.Combine(GrammarsFolder, "oire.punk", "source.punk.tmLanguage.json"), "[1, 2]");
        var (logger, sink) = CollectingSink.CreateLogger();
        var catalog = NewCatalog(logger);

        var grammar = catalog.LoadGrammar(catalog.FindLanguage("song.punk")!);

        grammar.Should().BeNull();
        sink.Events.Should().Contain(logEvent => logEvent.MessageTemplate.Text.StartsWith("Unable to load the grammar", StringComparison.Ordinal));
    }

    [Fact]
    public void LeavesOutAndTakesAwayWhatAnImportLeftHalfDone() {
        var leftover = Path.Combine(GrammarsFolder, ".import-0123");
        Directory.CreateDirectory(leftover);
        File.WriteAllText(Path.Combine(leftover, "package.json"), TestPackage.PunkManifest);

        var catalog = NewCatalog();

        catalog.FindLanguageById("punk").Should().BeNull();
        Directory.Exists(leftover).Should().BeFalse();
    }

    [Fact]
    public void NothingCanBeImportedWithNoGrammarsFolder() {
        GrammarCatalog catalog = new();
        var import = () => catalog.Import(PackagePath("punk.vsix"));

        catalog.CanImport.Should().BeFalse();
        import.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("oire", "punk", "oire.punk")]
    [InlineData(null, "punk", "punk")]
    [InlineData(null, null, "file")]
    [InlineData("a/b", "c:d", "a_b.c_d")]
    [InlineData("..", "..", "extension")]
    [InlineData(null, "con", "_con")]
    [InlineData("nul", "x", "_nul.x")]
    public void NamesTheFolderAfterThePublisherAndName(string? publisher, string? name, string expected) {
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json)) {
            writer.WriteStartObject();
            if (publisher is not null) {
                writer.WriteString("publisher", publisher);
            }

            if (name is not null) {
                writer.WriteString("name", name);
            }

            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(json.ToArray());

        GrammarImporter.FolderNameOf(document.RootElement, Path.Combine(folder, "file.vsix")).Should().Be(expected);
    }
}
