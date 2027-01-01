using Serilog;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Themes.Reader;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Oire.Stilion.Coloring;

/// <summary>
/// The languages Stilion colors and their grammars: those the user imported from VS Code extensions
/// (<see cref="Import"/>), those bundled in <c>TextMateSharp.Grammars</c>, the ones VS Code ships,
/// and those Stilion carries itself (<see cref="ExtraGrammars"/>). Finds the language of a file by its
/// name, loads its grammar, and loads a theme.
/// </summary>
/// <remarks>
/// An imported language comes before the bundled ones: it takes over the extensions and file names
/// of a bundled language that claims them, and a bundled language of its id, whose extensions and
/// file names it gets too, as VS Code merges a language's contributions; the user chose it.
/// The app's windows share one catalog, so a language one of them imports or removes reaches every
/// other (<see cref="LanguagesChanging"/>, <see cref="LanguagesChanged"/>). Every member must be
/// called on the GUI thread.
/// </remarks>
internal sealed class GrammarCatalog {
    /// <summary>
    /// Languages whose files start in another grammar than the first one their package lists.
    /// A PHP file is HTML until <c>&lt;?php</c>, so VS Code tokenizes it with <c>text.html.php</c>,
    /// which embeds <c>source.php</c>; <c>source.php</c> alone doesn't know <c>&lt;?php</c>.
    /// </summary>
    private static readonly Dictionary<string, string> FileScopeByLanguage = new(StringComparer.Ordinal) {
        ["php"] = "text.html.php",
    };

    /// <summary>
    /// Extensions of files in a bundled language that VS Code's extension doesn't claim, by language id: .NET's
    /// settings and resources are XML.
    /// </summary>
    private static readonly (string Extension, string LanguageId)[] MoreExtensions = [
        (".config", "xml"),
        (".resx", "xml"),
    ];

    /// <summary>
    /// The bundled languages' files known by their name, as VS Code's extensions declare them
    /// (<c>filenames</c>, which TextMateSharp doesn't read), by language id. Windows' file names
    /// ignore case, and so does VS Code here.
    /// </summary>
    private static readonly (string FileName, string LanguageId)[] BundledFileNames = [
        ("Dockerfile", "dockerfile"),
        ("Containerfile", "dockerfile"),
        ("Jenkinsfile", "groovy"),
        ("gitconfig", "properties"),
        (".env", "properties"),
        ("jakefile", "javascript"),
        ("composer.lock", "json"),
        (".watchmanconfig", "json"),
        ("babel.config.json", "jsonc"),
        (".babelrc.json", "jsonc"),
        (".ember-cli", "jsonc"),
        ("tsconfig.json", "jsonc"),
        ("jsconfig.json", "jsonc"),
        ("Makefile", "makefile"),
        ("GNUmakefile", "makefile"),
        ("OCamlMakefile", "makefile"),
        ("Snakefile", "python"),
        ("SConstruct", "python"),
        ("SConscript", "python"),
        ("Rakefile", "ruby"),
        ("Gemfile", "ruby"),
        ("Guardfile", "ruby"),
        ("Podfile", "ruby"),
        ("Capfile", "ruby"),
        ("Cheffile", "ruby"),
        ("Hobofile", "ruby"),
        ("Vagrantfile", "ruby"),
        ("Appraisals", "ruby"),
        ("Rantfile", "ruby"),
        ("Berksfile", "ruby"),
        ("Berksfile.lock", "ruby"),
        ("Thorfile", "ruby"),
        ("Puppetfile", "ruby"),
        ("Dangerfile", "ruby"),
        ("Brewfile", "ruby"),
        ("Fastfile", "ruby"),
        ("Appfile", "ruby"),
        ("Deliverfile", "ruby"),
        ("Matchfile", "ruby"),
        ("Scanfile", "ruby"),
        ("Snapfile", "ruby"),
        ("Gymfile", "ruby"),
        ("APKBUILD", "shellscript"),
        ("PKGBUILD", "shellscript"),
        (".envrc", "shellscript"),
        (".hushlogin", "shellscript"),
        ("zshrc", "shellscript"),
        ("zshenv", "shellscript"),
        ("zlogin", "shellscript"),
        ("zprofile", "shellscript"),
        ("zlogout", "shellscript"),
        ("bashrc_Apple_Terminal", "shellscript"),
        ("zshrc_Apple_Terminal", "shellscript"),
    ];

    /// <summary>
    /// The starts of file names that give a language whatever follows, such as <c>Dockerfile.dev</c>,
    /// as VS Code's <c>filenamePatterns</c> <c>Dockerfile.*</c> does.
    /// </summary>
    private static readonly (string Prefix, string LanguageId)[] FileNamePrefixes = [
        ("Dockerfile.", "dockerfile"),
        ("Containerfile.", "dockerfile"),
        ("Jenkinsfile.", "groovy"),
    ];

    private readonly RegistryOptions options;
    private readonly string? importedFolder;
    private readonly ILogger logger;
    private readonly List<BundledLanguage> bundledLanguages = [];
    private readonly Dictionary<string, CodeLanguage> byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CodeLanguage> byExtension = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CodeLanguage> byFileName = new(StringComparer.OrdinalIgnoreCase);
    private ImportedGrammars imported = ImportedGrammars.Empty;
    private Registry registry;

    /// <summary>
    /// Reads the bundled grammar packages, the languages Stilion carries, and those imported into
    /// <paramref name="importedFolder"/>.
    /// </summary>
    /// <param name="importedFolder">
    /// The grammars folder (<see cref="Utils.AppFolders.Grammars"/>), or null for none: then nothing
    /// is imported, and nothing can be.
    /// </param>
    /// <param name="logger">Where grammars that can't be read are logged; the app's logger when null.</param>
    public GrammarCatalog(string? importedFolder = null, ILogger? logger = null) {
        this.importedFolder = importedFolder;
        this.logger = (logger ?? Log.Logger).ForContext<GrammarCatalog>();
        // The registry needs a theme of its own to start with; tokens are colored through the
        // theme LoadTheme returns, never through this one.
        options = new RegistryOptions(ThemeName.LightPlus);

        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (var language in options.GetAvailableLanguages()) {
            if (!ids.Add(language.Id)) {
                // The Diff package is listed twice.
                continue;
            }

            var scope = FileScopeByLanguage.TryGetValue(language.Id, out var fileScope)
                ? fileScope
                : options.GetScopeByLanguageId(language.Id);
            if (scope is null) {
                continue;
            }

            var name = language.Aliases is [var alias, ..] && !String.IsNullOrEmpty(alias) ? alias : language.Id;
            List<string> fileNames = [.. BundledFileNames.Where(entry => entry.LanguageId == language.Id).Select(entry => entry.FileName)];
            List<string> extensions = [
                .. language.Extensions ?? [],
                .. MoreExtensions.Where(entry => entry.LanguageId == language.Id).Select(entry => entry.Extension),
            ];
            bundledLanguages.Add(new BundledLanguage(language.Id, name, scope, extensions, fileNames));
        }

        foreach (var language in ExtraGrammars.Languages) {
            if (ids.Add(language.Id)) {
                bundledLanguages.Add(language);
            }
        }

        registry = Reload();
    }

    /// <summary>
    /// Raised once an import or a removal changed the grammars folder, just before the languages are
    /// read again: the catalog still finds every file's language as it did.
    /// </summary>
    public event EventHandler? LanguagesChanging;

    /// <summary>
    /// Raised once the languages were read again after an import or a removal (<see cref="LanguagesChanging"/>
    /// came before), so each window colors its open documents as the languages now say.
    /// </summary>
    public event EventHandler? LanguagesChanged;

    /// <summary>Every language with a grammar, by name in alphabetical order.</summary>
    public IReadOnlyList<CodeLanguage> Languages { get; private set; } = [];

    /// <summary>Whether languages can be imported: the grammars folder is there.</summary>
    public bool CanImport => importedFolder is not null;

    /// <summary>The language with the id <paramref name="id"/>, such as <c>kotlin</c>, or null when none has it.</summary>
    public CodeLanguage? FindLanguageById(string id) {
        ArgumentNullException.ThrowIfNull(id);

        return byId.GetValueOrDefault(id);
    }

    /// <summary>
    /// The language of the file named <paramref name="fileName"/>: by its whole name first, such as
    /// <c>Makefile</c>, then by its longest extension a language takes, so <c>page.html.eex</c> is
    /// HTML with Elixir and <c>types.d.ts</c> TypeScript. Case is ignored.
    /// </summary>
    /// <param name="fileName">
    /// The file's name, or its path, whose name alone counts; an extension with its dot, such as
    /// <c>.cs</c>, is the name of a file with that extension.
    /// </param>
    /// <returns>The language, or null when no language takes the file.</returns>
    public CodeLanguage? FindLanguage(string fileName) {
        ArgumentNullException.ThrowIfNull(fileName);

        var name = Path.GetFileName(fileName);
        if (name.Length == 0) {
            return null;
        }

        if (byFileName.TryGetValue(name, out var named)) {
            return named;
        }

        foreach (var (prefix, languageId) in FileNamePrefixes) {
            if (name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
                return byId.GetValueOrDefault(languageId);
            }
        }

        for (var dot = name.IndexOf('.', StringComparison.Ordinal); dot >= 0 && dot < name.Length - 1;
            dot = name.IndexOf('.', dot + 1)) {
            if (byExtension.TryGetValue(name[dot..], out var language)) {
                return language;
            }
        }

        return null;
    }

    /// <summary>Loads the grammar for the file named <paramref name="fileName"/>.</summary>
    /// <param name="fileName">The file's name, or an extension with its dot (<see cref="FindLanguage"/>).</param>
    /// <returns>The grammar, or null when no language takes the file.</returns>
    public IGrammar? FindGrammar(string fileName) => FindLanguage(fileName) is { } language ? LoadGrammar(language) : null;

    /// <summary>Loads the grammar of <paramref name="language"/>.</summary>
    /// <returns>The grammar, or null when it couldn't be loaded.</returns>
    public IGrammar? LoadGrammar(CodeLanguage language) {
        ArgumentNullException.ThrowIfNull(language);

        try {
            return registry.LoadGrammar(language.Scope);
        } catch (Exception error) when (error is not OutOfMemoryException) {
            // An imported grammar whose file went, or was changed by hand: the file is shown uncolored.
            logger.Warning(error, "Unable to load the grammar {Scope} of {Language}", language.Scope, language.Name);
            return null;
        }
    }

    /// <summary>
    /// Imports the languages and grammars of the VS Code extension package at <paramref name="path"/>
    /// into the grammars folder (<see cref="GrammarImporter"/>), and lists them, before the bundled
    /// ones. An extension imported before is replaced.
    /// </summary>
    /// <returns>The names of the languages imported.</returns>
    /// <exception cref="InvalidOperationException">The grammars folder isn't there (<see cref="CanImport"/>).</exception>
    /// <exception cref="InvalidDataException">The package can't be imported; the message says why, for the user.</exception>
    /// <exception cref="IOException">A file couldn't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written.</exception>
    public IReadOnlyList<string> Import(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (importedFolder is null) {
            throw new InvalidOperationException("The grammars folder isn't there, so nothing can be imported.");
        }

        var names = new GrammarImporter(this, importedFolder).Import(path);
        ReloadAndTell();
        return names;
    }

    /// <summary>
    /// Deletes the extension <paramref name="language"/> was imported from, with every language and
    /// grammar it brought, and lists the languages that are left: a bundled language it took the
    /// place of comes back.
    /// </summary>
    /// <exception cref="ArgumentException">The language isn't imported, or its folder isn't in the grammars folder.</exception>
    /// <exception cref="IOException">The folder couldn't be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be deleted.</exception>
    public void Remove(CodeLanguage language) {
        ArgumentNullException.ThrowIfNull(language);

        var folder = language.ImportFolder;
        if (folder is null || importedFolder is null
            || !String.Equals(
                Path.GetDirectoryName(Path.GetFullPath(folder)),
                Path.GetFullPath(importedFolder).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase
            )) {
            throw new ArgumentException($"{language.Name} wasn't imported into the grammars folder.", nameof(language));
        }

        GrammarImporter.Delete(folder, logger);
        ReloadAndTell();
    }

    /// <summary>
    /// The registry an import proves its grammars through: <paramref name="grammars"/>, each by its
    /// scope as UTF-8 JSON, come first, then everything the catalog finds.
    /// </summary>
    /// <param name="grammars">The grammars being imported, by scope.</param>
    /// <param name="injections">The scopes of those that inject themselves into a scope, by that scope.</param>
    internal Registry CreateRegistry(
        IReadOnlyDictionary<string, byte[]> grammars,
        IReadOnlyDictionary<string, IReadOnlyList<string>> injections
    ) {
        ArgumentNullException.ThrowIfNull(grammars);
        ArgumentNullException.ThrowIfNull(injections);

        return new Registry(new GrammarLocator(
            options,
            scope => grammars.TryGetValue(scope, out var json) ? new MemoryStream(json, writable: false) : (Stream?)OpenImported(scope),
            scope => [.. injections.GetValueOrDefault(scope) ?? [], .. ImportedInjections(scope)]
        ));
    }

    /// <summary>
    /// Loads one of the bundled themes, such as <see cref="ThemeName.LightPlus"/> or
    /// <see cref="ThemeName.DarkPlus"/>.
    /// </summary>
    /// <param name="name">The theme.</param>
    /// <returns>The theme's colors.</returns>
    /// <exception cref="InvalidOperationException">The theme isn't bundled.</exception>
    public ThemeColors LoadTheme(ThemeName name) => new(ReadTheme(name));

    /// <summary>Reads one of the bundled themes, with the theme it includes.</summary>
    /// <param name="name">The theme.</param>
    /// <exception cref="InvalidOperationException">The theme isn't bundled.</exception>
    public Theme ReadTheme(ThemeName name) {
        var rawTheme = options.LoadTheme(name)
            ?? throw new InvalidOperationException($"The theme {name} isn't bundled with TextMateSharp.Grammars.");

        return Theme.CreateFromRawTheme(rawTheme, options);
    }

    /// <summary>
    /// Reads a VS Code color theme from <paramref name="json"/>, strict JSON with nothing it
    /// includes, as <see cref="ThemeImporter"/> writes an imported one.
    /// </summary>
    /// <param name="json">The theme's JSON, in UTF-8.</param>
    /// <exception cref="Exception">TextMateSharp couldn't read it, with whatever exception its reader threw.</exception>
    public Theme ReadTheme(Stream json) {
        ArgumentNullException.ThrowIfNull(json);

        using StreamReader reader = new(json, leaveOpen: true);
        var rawTheme = ThemeReader.ReadThemeSync(reader)
            ?? throw new InvalidDataException("The theme's JSON holds nothing.");
        return Theme.CreateFromRawTheme(rawTheme, options);
    }

    /// <summary>
    /// After an import or a removal: reads the languages again (<see cref="Reload"/>), raising
    /// <see cref="LanguagesChanging"/> before and <see cref="LanguagesChanged"/> after.
    /// </summary>
    private void ReloadAndTell() {
        LanguagesChanging?.Invoke(this, EventArgs.Empty);
        registry = Reload();
        LanguagesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Reads the imported grammars again, and lists every language: the imported ones first, so they
    /// take over the extensions and file names they claim, then the bundled ones.
    /// </summary>
    /// <returns>A registry of its own, which has loaded no grammar yet: one loaded before may be an imported one that went.</returns>
    private Registry Reload() {
        imported = importedFolder is null ? ImportedGrammars.Empty : ImportedGrammars.Read(importedFolder, logger);
        byId.Clear();
        byExtension.Clear();
        byFileName.Clear();

        foreach (var language in imported.Languages) {
            // VS Code merges what every extension contributes to a language of the same id.
            var bundled = bundledLanguages.Find(other => other.Id == language.Id);
            Add(
                new CodeLanguage(language.Id, language.Name ?? bundled?.Name ?? language.Id, language.Scope, language.Folder),
                language.Extensions.Concat(bundled?.Extensions ?? []),
                language.FileNames.Concat(bundled?.FileNames ?? [])
            );
        }

        foreach (var language in bundledLanguages) {
            Add(new CodeLanguage(language.Id, language.Name, language.Scope), language.Extensions, language.FileNames);
        }

        Languages = [.. byId.Values.OrderBy(language => language.Name, StringComparer.OrdinalIgnoreCase)];
        return new Registry(new GrammarLocator(options, OpenImported, ImportedInjections));
    }

    /// <summary>Opens the imported grammar of <paramref name="scope"/>, or gives null when none has it.</summary>
    private FileStream? OpenImported(string scope) =>
        imported.FilesByScope.TryGetValue(scope, out var file) ? File.OpenRead(file) : null;

    /// <summary>The scopes of the imported grammars that inject themselves into <paramref name="scope"/>.</summary>
    private IEnumerable<string> ImportedInjections(string scope) =>
        imported.InjectionsByTarget.GetValueOrDefault(scope) ?? [];

    /// <summary>
    /// Adds <paramref name="language"/>, and gives it each of <paramref name="extensions"/> and
    /// <paramref name="fileNames"/> no language added before took. A language of an id added before
    /// is left out.
    /// </summary>
    private void Add(CodeLanguage language, IEnumerable<string> extensions, IEnumerable<string> fileNames) {
        if (!byId.TryAdd(language.Id, language)) {
            return;
        }

        foreach (var extension in extensions) {
            // VS Code's lists hold a pattern or two, such as Log's *.log.?, which a name never ends with.
            if (extension.Length > 1 && extension[0] == '.' && !extension.Contains('*', StringComparison.Ordinal)) {
                byExtension.TryAdd(extension, language);
            }
        }

        foreach (var fileName in fileNames) {
            byFileName.TryAdd(fileName, language);
        }
    }
}
