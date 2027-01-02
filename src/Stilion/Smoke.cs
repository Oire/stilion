using System.Globalization;
using System.IO.Compression;
using System.Text;
using Oire.Stilion.Coloring;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;
using AccessibilityInfo = WxKit.AccessibilityInfo;
using AccessibleRole = WxKit.AccessibleRole;
using AnnouncementPriority = WxKit.AnnouncementPriority;
using BackendId = Refractor.BackendId;
using CodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;
using ControlText = Oire.Stilion.Engine.Utils.Constants.ControlText;
using App = Oire.Stilion.Utils.Constants.App;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;
using HResult = Oire.Stilion.Utils.Constants.HResult;
using SingleInstance = WxKit.SingleInstance;

namespace Oire.Stilion;

/// <summary>
/// The smoke check, run with <c>--smoke</c>: proves that TextMateSharp loads the C# grammar and the
/// Light+ theme and tokenizes code as expected, then that the settings file is read, that a real
/// <see cref="MainWindow"/> builds its menus, has the program's icon, colors C# and Kotlin through
/// WxKit's <c>SetStyles</c>, names its editors for screen readers, switches tabs in the order the
/// settings chose and writes no session, that prism (Refractor) starts, that a Windows-1251 file is
/// guessed and read, that the grammars Stilion carries load and color Kotlin,
/// that VS Code themes and languages import, that a session with an unsaved tab is kept and
/// restored, that a copy started later hands its command line to the running one, that an update's
/// signature and appcast are read, with no server asked, that the list of tools is read, that the installed copy
/// finds the ripgrep beside it and searches with it, and that Windows says what opens a type of file, in whatever build
/// runs it. The published build (Native AOT, if it's kept) is checked
/// this way, from a folder holding only the executable: it's what proves WxKit's native shim and its
/// styling, the settings' and the session's generated serializers, prism, the legacy code pages and
/// UTF.Unknown, the grammars embedded in the executable, the theme and zip readers, and grammars read
/// from files, property lists among them, WxKit's single instance and its named pipe, and the shell's associations, work
/// there.
/// </summary>
internal static class Smoke {
    /// <summary>What the types of file made up for <see cref="CheckAssociations"/> begin with.</summary>
    internal const string SmokeExtension = $".{App.CommandName}-smoke-";

    /// <summary>
    /// The C# lines the smoke check tokenizes. Line 3 opens a block comment that line 4 is still
    /// inside, so the tokenizer state has to carry from one line to the next.
    /// </summary>
    internal static readonly IReadOnlyList<string> Lines = [
        "using System;",
        "public sealed class Sample {",
        "    /* A comment that opens here",
        "       and goes on here. */",
        "    private const string Text = \"hello\";",
        "}",
    ];

    /// <summary>The checks <c>--smoke</c> runs on <see cref="Lines"/>.</summary>
    internal static readonly IReadOnlyList<SmokeExpectation> BuiltInExpectations = [
        new(1, "using", "keyword.other.directive.using.cs"),
        new(2, "class", "storage.type.class.cs"),
        new(2, "Sample", "entity.name.type.class.cs"),
        new(3, "A comment", "comment.block.cs"),
        new(4, "and goes on", "comment.block.cs"),
        new(5, "string", "keyword.type.string.cs"),
        new(5, "hello", "string.quoted.double.cs"),
    ];

    /// <summary>
    /// The Russian text the text file check saves in Windows-1251 and reads back: enough letters
    /// for UTF.Unknown to tell the code page.
    /// </summary>
    private const string Windows1251Text = "Привет, мир! Это проверка кодировки.\nВторая строка текста.\n";

    /// <summary>Windows-1251's code page.</summary>
    private const int Windows1251 = 1251;

    /// <summary>
    /// The settings file the window check reads: Ctrl+Tab in tab order, which isn't the default, so
    /// only a file read through the generated serializer gives it.
    /// </summary>
    private const string SettingsJson = """
        {
          // Comments and trailing commas, as a file edited by hand may have.
          "general": { "ctrlTabOrder": "TabOrder", },
        }
        """;

    /// <summary>The scopes of a C# block comment, which the theme check colors.</summary>
    private static readonly List<string> CommentScopes = ["source.cs", "comment.block.cs"];

    /// <summary>The theme the theme check imports, as VS Code writes one: a comment and a trailing comma.</summary>
    private const string ThemeJson = """
        // The smoke check's theme.
        {
          "name": "Smoke Packaged",
          "colors": { "editor.background": "#123456", },
          "tokenColors": [ { "scope": "comment", "settings": { "foreground": "#654321" } } ],
        }
        """;

    /// <summary>A theme that takes all its colors from <see cref="ThemeJson"/>, through <c>include</c>.</summary>
    private const string IncludingThemeJson = """{ "name": "Smoke Included", "include": "./base.json" }""";

    /// <summary>The manifest of the package the theme check imports, holding <see cref="ThemeJson"/>.</summary>
    private const string PackageJson = """
        { "contributes": { "themes": [ { "label": "Smoke Packaged", "path": "./themes/smoke.json" } ] } }
        """;

    /// <summary><see cref="ThemeJson"/>'s background, as a <c>COLORREF</c>.</summary>
    private const int SmokeThemeBackground = 0x563412;

    /// <summary><see cref="ThemeJson"/>'s comment color, as a <c>COLORREF</c>.</summary>
    private const int SmokeThemeCommentColor = 0x214365;

    /// <summary>The color Light+ gives a comment.</summary>
    private const string LightPlusCommentColor = "#008000";

    /// <summary>
    /// The manifest of the package the language check imports: a language with a JSON grammar, and
    /// one with a grammar written as a property list.
    /// </summary>
    private const string LanguagePackageJson = """
        {
          "publisher": "oire",
          "name": "smoke",
          "contributes": {
            "languages": [
              { "id": "smoke", "aliases": ["Smoke"], "extensions": [".smoke"] },
              { "id": "smokeplist", "aliases": ["Smoke List"], "extensions": [".smokeplist"] }
            ],
            "grammars": [
              { "language": "smoke", "scopeName": "source.smoke", "path": "./syntaxes/smoke.tmLanguage.json" },
              { "language": "smokeplist", "scopeName": "source.smokeplist", "path": "./syntaxes/smoke.tmLanguage" }
            ]
          }
        }
        """;

    /// <summary>The JSON grammar the language check imports, as VS Code's are written: a comment and a trailing comma.</summary>
    private const string SmokeGrammarJson = """
        // The smoke check's grammar.
        { "scopeName": "source.smoke", "patterns": [ { "match": "\\bsmoke\\b", "name": "keyword.control.smoke" }, ], }
        """;

    /// <summary>The property list grammar the language check imports.</summary>
    private const string SmokeGrammarPlist = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>scopeName</key><string>source.smokeplist</string>
          <key>patterns</key>
          <array>
            <dict><key>match</key><string>\bfire\b</string><key>name</key><string>keyword.control.smokeplist</string></dict>
          </array>
        </dict>
        </plist>
        """;

    /// <summary>The appcast the update check reads.</summary>
    private const string UpdateAppcast = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" xmlns:oire="{LocalizedAppCastGenerator.NotesNamespace}">
          <channel>
            <item>
              <description>English</description>
              <oire:notes xml:lang="de">Deutsch</oire:notes>
              <enclosure url="https://example.com/setup.exe" sparkle:version="1.2.3.4" length="5" sparkle:os="windows" sparkle:signature="c2ln" />
            </item>
          </channel>
        </rss>
        """;

    /// <summary>
    /// The Kotlin line the grammar check tokenizes, with a grammar embedded in the executable rather
    /// than one of <c>TextMateSharp.Grammars</c>'s.
    /// </summary>
    internal const string KotlinLine = "fun main() = println(\"hello\")";

    /// <summary>How long one line may take to tokenize; far more than any of these lines need.</summary>
    private static readonly TimeSpan LineTimeLimit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Text the window check reads the color of, as (line counted from 1, text on it): a keyword,
    /// and a line that is a comment only because the line before it opened one.
    /// </summary>
    private static readonly IReadOnlyList<(int Line, string Text)> ColorChecks = [
        (2, "class"),
        (4, "and goes on"),
    ];

    /// <summary>
    /// Loads the C# grammar and the Light+ theme, tokenizes <see cref="Lines"/> and checks
    /// <paramref name="expectations"/> and the theme's comment color, then runs
    /// <see cref="CheckWindow"/>. Must be called on the GUI thread, inside <c>Application.Run</c>.
    /// </summary>
    /// <param name="expectations">The scopes to check.</param>
    /// <param name="failureFile">
    /// Where to write what failed. It's deleted first, so it exists only after a failed run.
    /// </param>
    /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.Error"/> when a check failed.</returns>
    public static Task<int> RunAsync(IReadOnlyList<SmokeExpectation> expectations, string failureFile) =>
        RunAsync(expectations, failureFile, CheckWindow);

    /// <summary>
    /// <see cref="RunAsync(IReadOnlyList{SmokeExpectation}, String)"/> with <paramref name="checkWindow"/>
    /// in place of <see cref="CheckWindow"/>, so a test can see it runs and reports.
    /// </summary>
    internal static async Task<int> RunAsync(
        IReadOnlyList<SmokeExpectation> expectations,
        string failureFile,
        Func<string?> checkWindow
    ) {
        ArgumentNullException.ThrowIfNull(expectations);
        ArgumentException.ThrowIfNullOrEmpty(failureFile);
        ArgumentNullException.ThrowIfNull(checkWindow);

        File.Delete(failureFile);

        string? failure;
        try {
            failure = Check(expectations);
        } catch (Exception ex) {
            // Under Native AOT a grammar or theme that fails to load throws here; the failure file
            // is the only place the published build can report it.
            failure = $"The smoke check threw an exception: {ex}";
        }

        string? windowFailure;
        try {
            windowFailure = checkWindow();
        } catch (Exception ex) {
            // A native call the AOT build got wrong throws here.
            windowFailure = $"The window check threw an exception: {ex}";
        }

        string? announcerFailure;
        try {
            announcerFailure = CheckAnnouncer();
        } catch (Exception ex) {
            // prism missing from the link, or failing to start, throws here.
            announcerFailure = $"The announcer check threw an exception: {ex}";
        }

        string? textFileFailure;
        try {
            textFileFailure = CheckTextFiles();
        } catch (Exception ex) {
            // A code page or UTF.Unknown's data trimmed out of the published build throws here.
            textFileFailure = $"The text file check threw an exception: {ex}";
        }

        string? grammarFailure;
        try {
            grammarFailure = CheckCarriedGrammars();
        } catch (Exception ex) {
            // A grammar left out of the executable, or one its JSON reader can't read there, throws here.
            grammarFailure = $"The grammar check threw an exception: {ex}";
        }

        string? themeFailure;
        try {
            themeFailure = CheckImportedThemes();
        } catch (Exception ex) {
            // The JSON reader, the zip reader or TextMateSharp's theme reader failing there throws here.
            themeFailure = $"The theme check threw an exception: {ex}";
        }

        string? languageFailure;
        try {
            languageFailure = CheckImportedLanguages();
        } catch (Exception ex) {
            // The zip, JSON or XML reader, or TextMateSharp reading a grammar from a file, failing there throws here.
            languageFailure = $"The language check threw an exception: {ex}";
        }

        string? sessionFailure;
        try {
            sessionFailure = CheckSession();
        } catch (Exception ex) {
            // The session's generated serializer, or a file written and renamed, failing there throws here.
            sessionFailure = $"The session check threw an exception: {ex}";
        }

        string? handOverFailure;
        try {
            handOverFailure = await CheckHandOverAsync();
        } catch (Exception ex) {
            // WxKit's named pipe, its message frame or the command line's generated regex failing there throws here.
            handOverFailure = $"The hand-over check threw an exception: {ex}";
        }

        string? updateFailure;
        try {
            updateFailure = CheckUpdates();
        } catch (Exception ex) {
            // NetSparkle's appcast reader or its signatures failing there throws here.
            updateFailure = $"The update check threw an exception: {ex}";
        }

        string? toolFailure;
        try {
            // Waited for here: the windows of the checks before are gone, and once the event loop is idle with no window
            // it ends, before the search does.
            toolFailure = Task.Run(() => CheckToolsAsync(new RipgrepLocator(), AppContext.BaseDirectory)).GetAwaiter().GetResult();
        } catch (Exception ex) {
            // The embedded list, its generated reader or that of ripgrep's messages failing there throws here.
            toolFailure = $"The tool check threw an exception: {ex}";
        }

        string? associationFailure;
        try {
            associationFailure = CheckAssociations();
        } catch (Exception ex) {
            // The shell's COM object, or the slot of its method, going wrong there throws here.
            associationFailure = $"The association check threw an exception: {ex}";
        }

        string?[] failures = [
            failure,
            windowFailure,
            announcerFailure,
            textFileFailure,
            grammarFailure,
            themeFailure,
            languageFailure,
            sessionFailure,
            handOverFailure,
            updateFailure,
            toolFailure,
            associationFailure,
        ];
        if (failures.All(text => text is null)) {
            return ExitCode.Success;
        }

        File.WriteAllText(
            failureFile,
            String.Join(
                Environment.NewLine,
                failures.OfType<string>().Select(text => text.TrimEnd())
            )
        );

        return ExitCode.Error;
    }

    /// <summary>
    /// Checks a signature known to be right, and the same one for other bytes, and reads an appcast with notes in
    /// two languages: what proves NetSparkle works in the published build. It asks no server anything.
    /// </summary>
    /// <returns>What failed, or null.</returns>
    internal static string? CheckUpdates() {
        // The second test of RFC 8032, section 7.1: nobody's key.
        var key = Convert.ToBase64String(Convert.FromHexString("3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c"));
        var signature = Convert.ToBase64String(Convert.FromHexString(
            "92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da"
                + "085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00"
        ));
        if (!UpdateService.IsSigned([0x72], signature, key)) {
            return "The update check refused a right signature.";
        }

        if (UpdateService.IsSigned([0x73], signature, key)) {
            return "The update check took a wrong signature.";
        }

        var item = new LocalizedAppCastGenerator(static () => "de").DeserializeAppCast(UpdateAppcast).Items.SingleOrDefault();
        return item is { Version: "1.2.3.4", Description: "Deutsch", UpdateSize: 5, IsWindowsUpdate: true }
            ? null
            : $"The update check read the appcast as version {item?.Version}, notes {item?.Description}, size {item?.UpdateSize}.";
    }

    /// <summary>
    /// Checks that the embedded list of tools is read, with what a download of ripgrep needs, which it doesn't start.
    /// When there's a ripgrep in <paramref name="programFolder"/>, as the installer puts it there, checks too that
    /// <paramref name="locator"/> finds that one and that a search with it finds a word in a file.
    /// </summary>
    /// <returns>What failed, or null.</returns>
    internal static async Task<string?> CheckToolsAsync(RipgrepLocator locator, string programFolder) {
        var ripgrep = ToolManifest.Embedded.GetTool(RipgrepController.ToolId);
        if (ripgrep is not { Version.Length: > 0, Archives: [{ Size: > 0, Sha256.Length: 64 } archive, ..] }
            || !UpdateSource.IsHttps(archive.Url)) {
            return $"Tools: the list has {ripgrep}.";
        }

        var installed = Path.Combine(programFolder, "rg.exe");
        if (!File.Exists(installed)) {
            return null;
        }

        var found = locator.Locate().Path;
        if (!String.Equals(found, installed, StringComparison.OrdinalIgnoreCase)) {
            return $"Tools: ripgrep was found at {found}, not at {installed}.";
        }

        var root = Path.Combine(Path.GetTempPath(), $"{App.CommandName}-smoke-{Guid.NewGuid():N}");
        try {
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(Path.Combine(root, "smoke.txt"), "One line.\nThe smoke is here.\n");
            await using LocalWorkspace workspace = new(root, ripgrep: locator);
            List<SearchMatch> matches = [];
            await foreach (var batch in workspace.SearchAsync(new SearchQuery("smoke"), [], CancellationToken.None)) {
                matches.AddRange(batch.Files.SelectMany(static file => file.Matches));
            }

            return matches is [{ Line: 2, Column: 5 }]
                ? null
                : $"Tools: the search with {installed} found {matches.Count} matches: {String.Join(", ", matches)}.";
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Checks that Windows says nothing opens a type of file made up for this, and that it names no program for a ProgID
    /// that isn't there: what proves that the shell's COM object and its functions work in the published build. It runs on
    /// users' computers too, so it asks about no type of theirs, registers nothing, and takes away the key Windows makes for
    /// each type it's asked about.
    /// </summary>
    /// <returns>What failed, or null.</returns>
    internal static string? CheckAssociations() {
        WindowsAssociationRegistry registry = new();
        var extension = $"{SmokeExtension}{Guid.NewGuid():N}";
        try {
            var result = WindowsAssociationRegistry.QueryCurrentDefault(extension, out var opener);
            if (result != HResult.NoAssociation) {
                return $"The association check got {result:X8}, {opener ?? "nothing"}, for a type of file that isn't there.";
            }
        } finally {
            registry.DeleteEmptyNote(extension);
        }

        var name = registry.ReadProgramName($"{App.ProgIdPrefix}Smoke");
        return name is null ? null : $"The association check read the name {name} for a ProgID that isn't there.";
    }

    /// <summary>
    /// Imports a VS Code theme file, with a comment and an include, and a <c>.vsix</c> package holding
    /// a theme, into a themes folder of its own, and checks the editor would show each in its colors:
    /// what proves System.Text.Json's reader, the zip reader and TextMateSharp's theme reader work in
    /// the published build.
    /// </summary>
    /// <returns>What failed, or null when both themes were imported with their colors.</returns>
    internal static string? CheckImportedThemes() {
        var root = Path.Combine(Path.GetTempPath(), $"{App.CommandName}-smoke-{Guid.NewGuid():N}");
        try {
            var themesFolder = Path.Combine(root, "themes");
            Directory.CreateDirectory(themesFolder);
            File.WriteAllText(Path.Combine(root, "base.json"), ThemeJson);
            var file = Path.Combine(root, "smoke.json");
            File.WriteAllText(file, IncludingThemeJson);
            var package = Path.Combine(root, "smoke.vsix");
            using (var archive = ZipFile.Open(package, ZipArchiveMode.Create)) {
                using (StreamWriter writer = new(archive.CreateEntry("extension/package.json").Open())) {
                    writer.Write(PackageJson);
                }

                using (StreamWriter writer = new(archive.CreateEntry("extension/themes/smoke.json").Open())) {
                    writer.Write(ThemeJson);
                }
            }

            ThemeCatalog themes = new(new GrammarCatalog(), themesFolder);
            StringBuilder failures = new();
            foreach (var (path, name) in new[] { (file, "Smoke Included"), (package, "Smoke Packaged") }) {
                var imported = themes.Import(path);
                if (imported is not [var importedName] || importedName != name) {
                    failures.AppendLine(
                        CultureInfo.InvariantCulture,
                        $"Themes: {path} imported {String.Join(", ", imported)}, not {name}."
                    );
                    continue;
                }

                var colors = themes.Choose(
                    new AppearanceSettings { ThemeMode = ThemeMode.Fixed, FixedTheme = name },
                    new SystemTheme(SystemThemeKind.Light, 0x000000, 0xFFFFFF)
                );
                var comment = colors.GetColor(CommentScopes);
                if (colors.DefaultBackground != SmokeThemeBackground || comment != SmokeThemeCommentColor) {
                    failures.AppendLine(
                        CultureInfo.InvariantCulture,
                        $"Themes: {name} shows a background of 0x{colors.DefaultBackground:X6} and comments in 0x{comment:X6}."
                    );
                }
            }

            return failures.Length == 0 ? null : failures.ToString();
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Imports a <c>.vsix</c> package holding a JSON grammar and a property list grammar into a
    /// grammars folder of its own, then reads that folder as the app does at start and tokenizes a
    /// keyword of each language with its grammar, read from its file: what proves the zip, JSON and
    /// XML readers and TextMateSharp's grammar reader work on imported grammars in the published build.
    /// </summary>
    /// <returns>What failed, or null when both languages were imported and color their keywords.</returns>
    internal static string? CheckImportedLanguages() {
        var root = Path.Combine(Path.GetTempPath(), $"{App.CommandName}-smoke-{Guid.NewGuid():N}");
        try {
            var grammarsFolder = Path.Combine(root, "grammars");
            Directory.CreateDirectory(grammarsFolder);
            var package = Path.Combine(root, "smoke.vsix");
            using (var archive = ZipFile.Open(package, ZipArchiveMode.Create)) {
                foreach (var (entry, text) in new[] {
                    ("extension/package.json", LanguagePackageJson),
                    ("extension/syntaxes/smoke.tmLanguage.json", SmokeGrammarJson),
                    ("extension/syntaxes/smoke.tmLanguage", SmokeGrammarPlist),
                }) {
                    using StreamWriter writer = new(archive.CreateEntry(entry).Open());
                    writer.Write(text);
                }
            }

            var imported = new GrammarCatalog(grammarsFolder).Import(package);
            if (imported is not ["Smoke", "Smoke List"]) {
                return $"Languages: smoke.vsix imported {String.Join(", ", imported)}, not Smoke and Smoke List.";
            }

            // Read from the folder, as at the next start.
            GrammarCatalog catalog = new(grammarsFolder);
            StringBuilder failures = new();
            foreach (var (fileName, line, scope) in new[] {
                ("sample.smoke", "smoke", "keyword.control.smoke"),
                ("sample.smokeplist", "fire", "keyword.control.smokeplist"),
            }) {
                var grammar = catalog.FindGrammar(fileName);
                var scopes = grammar?.TokenizeLine(line, null, LineTimeLimit).Tokens.FirstOrDefault()?.Scopes ?? [];
                if (!scopes.Contains(scope)) {
                    failures.AppendLine(
                        CultureInfo.InvariantCulture,
                        $"Languages: \"{line}\" in {fileName} has the scopes {String.Join(" ", scopes)}, not {scope}."
                    );
                }
            }

            return failures.Length == 0 ? null : failures.ToString();
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Reads <see cref="SettingsJson"/> as the settings file of a folder of its own, then shows a
    /// <see cref="MainWindow"/> with those settings, announcing through prism's silent No Speech
    /// backend, with <see cref="Lines"/> as C#, lets its controller color them in Light+, reads
    /// colors back (<see cref="TextColorizer.GetColor"/>), checks them against what the theme gives
    /// the tokens there, checks the window has its menus and the editor's MSAA name, opens a second
    /// tab and colors Kotlin in it likewise, goes back to the first with Ctrl+Tab's command, and
    /// closes the window, which writes no session. Must be called on the GUI thread.
    /// </summary>
    /// <returns>
    /// What failed, or null when the settings were read, every color is the theme's, the menus are
    /// there, each editor reads as its document, the tabs switched, and nothing but the settings
    /// was written.
    /// </returns>
    internal static string? CheckWindow() {
        var text = String.Join(ControlText.LineBreak, Lines);
        var root = Path.Combine(Path.GetTempPath(), $"{App.CommandName}-smoke-{Guid.NewGuid():N}");
        try {
            AppFolders folders = new(root, root);
            File.WriteAllText(Path.Combine(folders.Settings, SettingsService.FileName), SettingsJson);
            SettingsService settings = new(folders);
            var order = settings.Load().General.CtrlTabOrder;
            if (order != CtrlTabOrder.TabOrder) {
                return $"Settings: the file asks for Ctrl+Tab in tab order, and {order} was read.";
            }

            var failure = CheckWindow(text, folders, settings);
            // A window no session keeps, as in a check run, writes none: nothing but the settings file.
            var written = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(path => Path.GetFileName(path) != SettingsService.FileName)
                .Select(path => Path.GetRelativePath(root, path))
                .ToList();
            return written.Count == 0
                ? failure
                : (failure ?? String.Empty) + $"Window: closing it wrote {String.Join(", ", written)}.";
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The window part of <see cref="CheckWindow()"/>, with the settings read.</summary>
    private static string? CheckWindow(string text, AppFolders folders, SettingsService settings) {
        using PrismAnnouncer prism = new(
            static prism => PrismAnnouncer.CreateInitialized(prism, BackendId.NoSpeech),
            registry: null,
            logger: null
        );
        MainWindow window = new(folders, settings, prism, AssociationService.ForCheckRun());
        try {
            window.ShowWithEditorFocused();
            window.Page.SetLanguage(".cs");
            window.Coloring.Load(text);
            TextColorizer colorizer = new(window.Editor);

            LineTokenizer expected = new(
                new GrammarCatalog().FindGrammar(".cs")
                    ?? throw new InvalidOperationException("The C# grammar didn't load."),
                window.Page.Theme
            );
            expected.Load(text);

            StringBuilder failures = new();
            foreach (var (line, part) in ColorChecks) {
                var position = expected.GetLineStart(line - 1)
                    + Lines[line - 1].IndexOf(part, StringComparison.Ordinal);
                var color = expected.GetRuns(line - 1, line - 1)
                    .First(run => run.Start <= position && position < run.Start + run.Length)
                    .Color;
                var shown = colorizer.GetColor(position);
                if (color == window.Page.Theme.DefaultForeground) {
                    failures.AppendLine(
                        CultureInfo.InvariantCulture,
                        $"Window, line {line}, \"{part}\": the theme gives it the default color, which proves nothing."
                    );
                } else if (shown != color) {
                    failures.AppendLine(
                        CultureInfo.InvariantCulture,
                        $"Window, line {line}, \"{part}\": the editor shows 0x{shown:X6}, the theme gives 0x{color:X6}."
                    );
                }
            }

            if (window.MenuBar is not { Menus.Count: > 0 }) {
                failures.AppendLine("Window: the main window has no menus.");
            }

            // It's read from the program's resources, which the publish merges with wxWidgets' own.
            if (window.Icons.Count != WindowIcon.Sizes.Count) {
                failures.AppendLine(
                    CultureInfo.InvariantCulture,
                    $"Window: the main window has its icon in {window.Icons.Count} of {WindowIcon.Sizes.Count} sizes."
                );
            }

            var first = window.Page;
            CheckEditorName(first, failures);
            window.Commands.Run(CommandId.New);
            CheckKotlinTab(window, failures);
            window.Commands.Run(CommandId.NextTab);
            if (window.Tabs.Count != 2 || !ReferenceEquals(window.Tabs.Current, first)) {
                failures.AppendLine(
                    CultureInfo.InvariantCulture,
                    $"Window: Ctrl+Tab in tab order didn't go back to the first of {window.Tabs.Count} tabs."
                );
            }

            return failures.Length == 0 ? null : failures.ToString();
        } finally {
            window.Close(force: true);
        }
    }

    /// <summary>
    /// Shows <see cref="KotlinLine"/> in the window's current tab as a <c>.kt</c> file's, lets its
    /// controller color it, and checks <c>fun</c> shows the color the theme gives it: a grammar embedded
    /// in the executable, colored in the editor.
    /// </summary>
    private static void CheckKotlinTab(MainWindow window, StringBuilder failures) {
        var page = window.Page;
        page.SetLanguage(".kt");
        page.Coloring.Load(KotlinLine);
        var grammar = window.Grammars.FindGrammar("Sample.kt");
        if (grammar is null) {
            failures.AppendLine("Window: no grammar colors a .kt file.");
            return;
        }

        LineTokenizer expected = new(grammar, page.Theme);
        expected.Load(KotlinLine);
        var color = expected.GetRuns(0, 0).First(run => run.Start == 0).Color;
        var shown = new TextColorizer(page.Editor).GetColor(0);
        if (color == page.Theme.DefaultForeground) {
            failures.AppendLine("Window, Kotlin, \"fun\": the theme gives it the default color, which proves nothing.");
        } else if (shown != color) {
            failures.AppendLine(
                CultureInfo.InvariantCulture,
                $"Window, Kotlin, \"fun\": the editor shows 0x{shown:X6}, the theme gives 0x{color:X6}."
            );
        }

        CheckEditorName(page, failures);
    }

    /// <summary>
    /// Checks the name screen readers read for <paramref name="page"/>'s editor through MSAA is its
    /// document's (<see cref="AccessibleNamer"/>), and its role editable text.
    /// </summary>
    private static void CheckEditorName(EditorPage page, StringBuilder failures) {
        var editor = AccessibilityInfo.Of(page.Editor);
        if (editor.Name != page.DocumentName || editor.Role != AccessibleRole.Text) {
            failures.AppendLine(
                CultureInfo.InvariantCulture,
                $"Window: the editor of {page.DocumentName} reads as \"{editor.Name}\", {editor.Role}, through MSAA."
            );
        }
    }

    /// <summary>
    /// Keeps the session of a window holding an unsaved untitled tab colored as C# by hand, in a
    /// session folder of its own, exits as the last window does, then reads the session back and
    /// restores it into a new window: proves the session's generated serializer, and the backups
    /// written through a temporary file and a rename, work in the build that runs it. Must be called
    /// on the GUI thread.
    /// </summary>
    /// <returns>What failed, or null when the tab came back with its text, unsaved, in C#.</returns>
    internal static string? CheckSession() {
        var root = Path.Combine(Path.GetTempPath(), $"{App.CommandName}-smoke-{Guid.NewGuid():N}");
        try {
            AppFolders folders = new(root, root);
            SettingsService settings = new(folders);
            using PrismAnnouncer prism = new(
                static prism => PrismAnnouncer.CreateInitialized(prism, BackendId.NoSpeech),
                registry: null,
                logger: null
            );
            var text = String.Join(ControlText.LineBreak, Lines);

            using (SessionService session = new(folders)) {
                MainWindow window = new(folders, settings, prism, AssociationService.ForCheckRun());
                try {
                    session.Attach(window);
                    window.Page.Editor.WriteText(text);
                    window.Page.ChangeLanguage(window.Grammars.FindLanguage(".cs"));
                    // As the last window closes: written at once, and nothing after.
                    session.Exit();
                } finally {
                    window.Destroy();
                }
            }

            using SessionService restoring = new(folders);
            if (restoring.Load() is not { Windows: [{ Tabs: [{ Backup: not null, Language: { } language }] } windowState] }) {
                return "Session: the session read back doesn't hold the window's unsaved tab and its language.";
            }

            MainWindow restored = new(folders, settings, prism, AssociationService.ForCheckRun());
            try {
                restoring.Attach(restored);
                var restoringWindow = restored.RestoreAsync(windowState);
                if (!restoringWindow.IsCompleted) {
                    return "Session: restoring an untitled tab waited, with nothing to read but its backup.";
                }

                restoringWindow.GetAwaiter().GetResult();
                var page = restored.Page;
                if (restored.Tabs.Count != 1 || page.Text != text) {
                    return $"Session: {restored.Tabs.Count} tabs came back, the first holding \"{page.Text}\".";
                }

                if (!page.Document.IsModified || page.Language?.Id != language) {
                    return $"Session: the tab came back modified {page.Document.IsModified}, as {page.Language?.Id ?? "plain text"}.";
                }

                restoring.Exit();
                return null;
            } finally {
                restored.Destroy();
            }
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Claims a single instance of a name of its own, never the app's, then claims it again as a copy
    /// started later would, with a command line (<see cref="CommandLineRouter.CreateMessage"/>), which
    /// returns only once the first's GUI thread took the message over WxKit's named pipe; and reads
    /// <c>file:line:column</c> of a file in a folder of its own (<see cref="StartupOptions.ResolvePath"/>).
    /// Proves the hand-over between two copies, and the command line's parsing, work in the build that
    /// runs it. Must be called on the GUI thread.
    /// </summary>
    /// <returns>What failed, or null when the message was taken and the path read.</returns>
    internal static async Task<string?> CheckHandOverAsync() {
        var root = Path.Combine(Path.GetTempPath(), $"{App.CommandName}-smoke-{Guid.NewGuid():N}");
        try {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "a.cs"), "class A {}\n");
            var request = StartupOptions.ResolvePath("a.cs:12:5", root);
            if (request != new OpenRequest(OpenRequestKind.File, Path.Combine(root, "a.cs"), 12, 5)) {
                return $"Hand-over: a.cs:12:5 was read as {request}.";
            }

            var name = $"{App.InstanceName}.Smoke-{Guid.NewGuid():N}";
            using var first = SingleInstance.Claim(name, CommandLineRouter.CreateMessage(root, []));
            if (first is null) {
                return "Hand-over: a name no copy held was taken already.";
            }

            // Off the GUI thread, as another process is: it waits for the GUI thread to take the message.
            using var second = await Task.Run(
                () => SingleInstance.Claim(name, CommandLineRouter.CreateMessage(root, ["a.cs:12:5"]))
            );
            return second is null ? null : "Hand-over: a copy started later didn't reach the first, and became one itself.";
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Starts prism (Refractor) through a <see cref="PrismAnnouncer"/> with its silent No Speech backend,
    /// which never reaches a real screen reader, and announces through it: proves prism is linked in and
    /// starts. Must be called on the GUI thread.
    /// </summary>
    /// <returns>What failed, or null when prism started and the announcer stayed silent.</returns>
    internal static string? CheckAnnouncer() {
        using PrismAnnouncer announcer = new(
            static prism => PrismAnnouncer.CreateInitialized(prism, BackendId.NoSpeech),
            registry: null,
            logger: null
        );
        if (announcer.BackendName is null) {
            return "Announcer: prism started no backend, not even No Speech.";
        }

        if (announcer.IsScreenReader || announcer.TryAnnounce(nameof(Smoke), AnnouncementPriority.Low)) {
            return $"Announcer: {announcer.BackendName} was taken for a screen reader.";
        }

        return null;
    }

    /// <summary>
    /// Saves <see cref="Windows1251Text"/> in Windows-1251 and reads it back with Windows-1252 as the
    /// fallback, so only UTF.Unknown's guess finds the code page: proves the legacy code pages and
    /// UTF.Unknown work in the build that runs it.
    /// </summary>
    /// <returns>What failed, or null when the text came back in Windows-1251, unchanged.</returns>
    internal static string? CheckTextFiles() {
        var bytes = TextFileEncoder.Encode(Windows1251Text, new TextFileFormat(Windows1251, false, LineEnding.Lf));
        var decoded = TextFileDecoder.Decode(bytes, fallbackCodePage: CodePage.Windows1252);
        if (decoded.Format.CodePage != Windows1251) {
            return $"Text files: a Windows-1251 file was read as code page {decoded.Format.CodePage}.";
        }

        return decoded.Text == Windows1251Text ? null : "Text files: a Windows-1251 file came back changed.";
    }

    /// <summary>
    /// Loads every grammar Stilion carries (<see cref="ExtraGrammars"/>) through a
    /// <see cref="GrammarCatalog"/>, and tokenizes <see cref="KotlinLine"/> as a <c>.kt</c> file's:
    /// proves the grammars embedded in the executable load in the build that runs it.
    /// </summary>
    /// <returns>What failed, or null when every grammar loaded and Kotlin's <c>fun</c> is a keyword.</returns>
    internal static string? CheckCarriedGrammars() {
        GrammarCatalog catalog = new();
        StringBuilder failures = new();
        foreach (var language in ExtraGrammars.Languages) {
            if (catalog.FindLanguageById(language.Id) is not { } found || catalog.LoadGrammar(found) is null) {
                failures.AppendLine(CultureInfo.InvariantCulture, $"Grammars: the {language.Name} grammar didn't load.");
            }
        }

        if (catalog.FindGrammar("Sample.kt") is not { } kotlin) {
            failures.AppendLine("Grammars: no grammar takes a .kt file.");
            return failures.ToString();
        }

        var keyword = kotlin.TokenizeLine(KotlinLine, null, LineTimeLimit).Tokens
            .FirstOrDefault(token => token.StartIndex == 0);
        if (keyword is null || !keyword.Scopes.Any(scope => ThemeColors.ScopeMatches(scope, "keyword"))) {
            failures.AppendLine(
                CultureInfo.InvariantCulture,
                $"Grammars: Kotlin's \"fun\" has the scopes {String.Join(" ", keyword?.Scopes ?? [])}, no keyword."
            );
        }

        return failures.Length == 0 ? null : failures.ToString();
    }

    /// <summary>Runs the checks.</summary>
    /// <returns>What failed, or null when everything passed.</returns>
    private static string? Check(IReadOnlyList<SmokeExpectation> expectations) {
        RegistryOptions options = new(ThemeName.LightPlus);
        Registry registry = new(options);
        var grammar = registry.LoadGrammar(options.GetScopeByLanguageId("csharp"));
        if (grammar is null) {
            return "The C# grammar didn't load.";
        }

        List<IToken[]> tokens = [];
        IStateStack? state = null;
        foreach (var line in Lines) {
            var result = grammar.TokenizeLine(line, state, LineTimeLimit);
            tokens.Add(result.Tokens);
            state = result.RuleStack;
        }

        StringBuilder failures = new();
        foreach (var expectation in expectations) {
            var failure = CheckExpectation(expectation, tokens);
            if (failure is not null) {
                failures.AppendLine(failure);
            }
        }

        var theme = registry.GetTheme();
        var commentColor = theme.Match(CommentScopes)
            .Where(rule => rule.foreground > 0)
            .Select(rule => theme.GetColor(rule.foreground))
            .FirstOrDefault();
        if (!String.Equals(commentColor, LightPlusCommentColor, StringComparison.OrdinalIgnoreCase)) {
            failures.AppendLine(
                CultureInfo.InvariantCulture,
                $"The Light+ theme colors a comment {commentColor ?? "with no color"}, not {LightPlusCommentColor}."
            );
        }

        return failures.Length == 0 ? null : failures.ToString();
    }

    /// <summary>Checks one expectation against the tokens of every line.</summary>
    /// <returns>What failed, or null when the expectation holds.</returns>
    private static string? CheckExpectation(SmokeExpectation expectation, List<IToken[]> tokens) {
        var where = $"Line {expectation.Line}, \"{expectation.Text}\"";
        if (expectation.Line < 1 || expectation.Line > Lines.Count) {
            return $"{where}: the sample has no such line; it has {Lines.Count}.";
        }

        var text = Lines[expectation.Line - 1];
        var column = text.IndexOf(expectation.Text, StringComparison.Ordinal);
        if (column < 0) {
            return $"{where}: the line \"{text}\" doesn't contain that text.";
        }

        var token = tokens[expectation.Line - 1]
            .FirstOrDefault(token => token.StartIndex <= column && column < token.EndIndex);
        if (token is null) {
            return $"{where}: no token covers column {column + 1}.";
        }

        if (token.Scopes.Any(scope => ThemeColors.ScopeMatches(scope, expectation.Scope))) {
            return null;
        }

        return $"{where}: expected scope {expectation.Scope}, got {String.Join(" ", token.Scopes)}.";
    }
}
