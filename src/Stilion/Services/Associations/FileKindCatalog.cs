using Oire.Stilion.Utils.Constants;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Services.Associations;

/// <summary>
/// The kinds of files the user can have Stilion open. The installer registers each kind's ProgID, and nothing for its
/// extensions: naming one there would make Windows ask about files that opened without a question before.
/// </summary>
/// <remarks>
/// A ProgID never changes once it was installed: what the user registered names it. Left out, and only in Open with
/// (<c>OpenWithTypes</c> in <c>installer/stilion.iss</c>), is what a double click runs, such as <c>.ps1</c>, shows in a
/// browser or a player, such as <c>.html</c>, or opens as a whole project elsewhere, such as <c>.csproj</c>, and
/// <c>.ts</c>, which is a video as often as TypeScript.
/// </remarks>
internal static class FileKindCatalog {
    /// <summary>The ProgID of the extensions that the user types, which no kind has.</summary>
    public const string OtherProgId = $"{App.ProgIdPrefix}OtherExtensions";

    /// <summary>The kinds, in the order they are shown in, with their names in the interface language of now.</summary>
    public static IReadOnlyList<FileKind> GetKinds() => [
        // TRANSLATORS: A kind of file, in the list of those Stilion can open: .txt and .log.
        Kind("PlainText", _("Plain text and logs"), ".txt", ".log"),
        // TRANSLATORS: A kind of file: text with marks for headings, lists and the like, such as Markdown or AsciiDoc.
        Kind("Markup", _("Markdown and other markup"), ".md", ".markdown", ".adoc", ".textile", ".om"),
        Kind(
            "Data",
            // TRANSLATORS: A kind of file: those that hold programs' settings or data, such as .json and .ini.
            _("Settings and data"),
            ".json", ".jsonc", ".yaml", ".yml", ".toml", ".ini", ".cfg", ".conf", ".properties", ".editorconfig"
        ),
        Kind(
            "Xml",
            // TRANSLATORS: A kind of file.
            _("XML"),
            ".xml", ".xsd", ".xsl", ".xslt", ".xaml", ".axaml", ".opml", ".xlf", ".xliff", ".wsdl", ".config", ".resx"
        ),
        // TRANSLATORS: A kind of file. Patches, .patch and .diff, hold the changes between two versions of some code.
        Kind("SqlAndPatches", _("SQL and patches"), ".sql", ".diff", ".patch"),
        // TRANSLATORS: A kind of file, as are the other programming languages below.
        Kind("CSharp", _("C#"), ".cs", ".csx"),
        Kind("FSharpAndVisualBasic", _("F# and Visual Basic"), ".fs", ".fsx", ".vb"),
        Kind("CAndCpp", _("C and C++"), ".c", ".h", ".cpp", ".hpp", ".cc", ".cxx", ".hxx"),
        Kind("JavaKotlinAndScala", _("Java, Kotlin and Scala"), ".java", ".kt", ".kts", ".scala"),
        Kind("RustAndGo", _("Rust and Go"), ".rs", ".go"),
        // Windows sees only the last part of a name, so Blade's .blade.php is here too.
        Kind("Php", _("PHP"), ".php"),
        Kind(
            "WebStylesAndScripts",
            // TRANSLATORS: A kind of file: the style sheets and the scripts of websites, such as .css and .jsx.
            _("Web styles and scripts"),
            ".css", ".scss", ".less", ".jsx", ".tsx", ".mjs", ".cjs"
        ),
        Kind(
            "WebTemplates",
            // TRANSLATORS: A kind of file: those a website makes its pages from, such as .twig and .razor.
            _("Web templates"),
            ".twig", ".latte", ".hbs", ".pug", ".ejs", ".cshtml", ".razor"
        ),
        Kind(
            "Scripts",
            // TRANSLATORS: A kind of file: languages such as Ruby, Lua and that of the shell.
            _("Scripting languages"),
            ".sh", ".psm1", ".psd1", ".rb", ".lua", ".pl", ".r", ".pyi"
        ),
        Kind(
            "OtherLanguages",
            // TRANSLATORS: A kind of file, the last in the list: the programming languages that no kind before has.
            _("Other languages"),
            ".swift", ".dart", ".hs", ".ml", ".ex", ".exs", ".erl", ".nim", ".zig"
        ),
    ];

    private static FileKind Kind(string id, string name, params string[] extensions) =>
        new(App.ProgIdPrefix + id, name, extensions);
}
