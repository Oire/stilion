using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Services.Associations;

public sealed class FileKindCatalogTests {
    /// <summary>What a double click runs, shows or opens as a project elsewhere, what Windows itself runs, and .ts.</summary>
    private static readonly string[] LeftOut = [
        ".bat", ".cmd", ".reg", ".vbs", ".wsf", ".js", ".py", ".pyw", ".ps1",
        ".html", ".htm", ".xhtml", ".svg", ".xspf",
        ".csproj", ".fsproj", ".vbproj", ".vcxproj", ".sln", ".slnx",
        ".ts",
        ".exe", ".com", ".msi", ".scr", ".lnk",
    ];

    public static TheoryData<string> Translations => [.. InterfaceLanguages.Codes.Where(code => code != InterfaceLanguages.English)];

    // The user agreed to these, in this order: docs/plans/010-file-associations.md, Decisions.
    [Fact]
    public void HasTheKindsTheUserAgreedTo() => FileKindCatalog.GetKinds()
        .Select(kind => $"{kind.Name}: {String.Join(' ', kind.Extensions)}")
        .Should().Equal(
            "Plain text and logs: .txt .log",
            "Markdown and other markup: .md .markdown .adoc .textile .om",
            "Settings and data: .json .jsonc .yaml .yml .toml .ini .cfg .conf .properties .editorconfig",
            "XML: .xml .xsd .xsl .xslt .xaml .axaml .opml .xlf .xliff .wsdl .config .resx",
            "SQL and patches: .sql .diff .patch",
            "C#: .cs .csx",
            "F# and Visual Basic: .fs .fsx .vb",
            "C and C++: .c .h .cpp .hpp .cc .cxx .hxx",
            "Java, Kotlin and Scala: .java .kt .kts .scala",
            "Rust and Go: .rs .go",
            "PHP: .php",
            "Web styles and scripts: .css .scss .less .jsx .tsx .mjs .cjs",
            "Web templates: .twig .latte .hbs .pug .ejs .cshtml .razor",
            "Scripting languages: .sh .psm1 .psd1 .rb .lua .pl .r .pyi",
            "Other languages: .swift .dart .hs .ml .ex .exs .erl .nim .zig"
        );

    [Fact]
    public void HasNoExtensionTwiceAndNoneThatIsLeftOut() {
        var extensions = FileKindCatalog.GetKinds().SelectMany(kind => kind.Extensions).ToList();

        extensions.Should().OnlyHaveUniqueItems().And.NotIntersectWith(LeftOut);
        extensions.Should().AllSatisfy(extension => extension.Should().MatchRegex(@"^\.[a-z0-9]+$"));
    }

    // Windows takes at most 39 characters, letters, digits and periods, and no digit first.
    [Fact]
    public void EachKindHasAProgIdOfItsOwnThatWindowsTakes() {
        string[] progIds = [.. FileKindCatalog.GetKinds().Select(kind => kind.ProgId), FileKindCatalog.OtherProgId];

        progIds.Should().OnlyHaveUniqueItems()
            .And.AllSatisfy(progId => progId.Should().MatchRegex(@"^Oire\.Stilion\.[A-Z][A-Za-z]+$"));
        progIds.Should().OnlyContain(progId => progId.Length <= 39);
    }

    // Those without a grammar open as plain text until one is bundled or imported.
    [Fact]
    public void StilionColorsEachButPlainTextAndThoseWithNoGrammarYet() {
        GrammarCatalog grammars = new();

        FileKindCatalog.GetKinds().SelectMany(kind => kind.Extensions)
            .Where(extension => grammars.FindGrammar($"name{extension}") is null)
            .Should().Equal(".txt", ".textile", ".om", ".twig", ".latte");
    }

    // The names are read at each call, since the language is chosen as Stilion starts.
    [Theory]
    [MemberData(nameof(Translations))]
    public Task TheNamesAreInTheInterfaceLanguage(string language) => Gui.Run(() => {
        var english = FileKindCatalog.GetKinds();
        using InterfaceLanguageScope scope = new(language);

        var kinds = FileKindCatalog.GetKinds();

        kinds.Select(kind => kind.ProgId).Should().Equal(english.Select(kind => kind.ProgId));
        kinds.Select(kind => kind.Name).Should().OnlyHaveUniqueItems();
        // Names of languages and formats alone are the same in every language.
        kinds.Where((kind, index) => kind.Name == english[index].Name).Select(kind => kind.Name)
            .Should().Equal("XML", "C#", "PHP");
    });
}
