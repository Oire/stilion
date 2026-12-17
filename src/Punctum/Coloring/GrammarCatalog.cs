using TextMateSharp.Grammars;
using TextMateSharp.Internal.Themes.Reader;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Oire.Punctum.Coloring;

/// <summary>
/// The languages Punctum colors and their grammars: those bundled in <c>TextMateSharp.Grammars</c>,
/// the ones VS Code ships, and those Punctum carries itself (<see cref="ExtraGrammars"/>). Finds the
/// language of a file by its name, loads its grammar, and loads a theme.
/// </summary>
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
    private readonly Registry registry;
    private readonly Dictionary<string, CodeLanguage> byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CodeLanguage> byExtension = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CodeLanguage> byFileName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads the bundled grammar packages and the languages Punctum carries.</summary>
    public GrammarCatalog() {
        // The registry needs a theme of its own to start with; tokens are colored through the
        // theme LoadTheme returns, never through this one.
        options = new RegistryOptions(ThemeName.LightPlus);
        registry = new Registry(new GrammarLocator(options));

        foreach (var language in options.GetAvailableLanguages()) {
            if (byId.ContainsKey(language.Id)) {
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
            Add(new CodeLanguage(language.Id, name, scope), language.Extensions ?? [], []);
        }

        foreach (var language in ExtraGrammars.Languages) {
            Add(new CodeLanguage(language.Id, language.Name, language.Scope), language.Extensions, language.FileNames);
        }

        foreach (var (fileName, languageId) in BundledFileNames) {
            if (byId.TryGetValue(languageId, out var language)) {
                byFileName.TryAdd(fileName, language);
            }
        }

        Languages = [.. byId.Values.OrderBy(language => language.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Every language with a grammar, by name in alphabetical order.</summary>
    public IReadOnlyList<CodeLanguage> Languages { get; }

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

    /// <summary>The TextMate scope of the grammar for the file named <paramref name="fileName"/>.</summary>
    /// <param name="fileName">The file's name, or an extension with its dot (<see cref="FindLanguage"/>).</param>
    /// <returns>The scope, such as <c>source.cs</c>, or null when no language takes the file.</returns>
    public string? FindScope(string fileName) => FindLanguage(fileName)?.Scope;

    /// <summary>
    /// The name of the language of the file named <paramref name="fileName"/>, as VS Code shows it in
    /// its status bar: the language's first alias, such as <c>C#</c>, or its id when it has none.
    /// </summary>
    /// <param name="fileName">The file's name, or an extension with its dot (<see cref="FindLanguage"/>).</param>
    /// <returns>The name, or null when no language takes the file.</returns>
    public string? FindLanguageName(string fileName) => FindLanguage(fileName)?.Name;

    /// <summary>Loads the grammar for the file named <paramref name="fileName"/>.</summary>
    /// <param name="fileName">The file's name, or an extension with its dot (<see cref="FindLanguage"/>).</param>
    /// <returns>The grammar, or null when no language takes the file.</returns>
    public IGrammar? FindGrammar(string fileName) => FindLanguage(fileName) is { } language ? LoadGrammar(language) : null;

    /// <summary>Loads the grammar of <paramref name="language"/>.</summary>
    /// <returns>The grammar, or null when it couldn't be loaded.</returns>
    public IGrammar? LoadGrammar(CodeLanguage language) {
        ArgumentNullException.ThrowIfNull(language);

        return registry.LoadGrammar(language.Scope);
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
    /// Adds <paramref name="language"/>, and gives it each of <paramref name="extensions"/> and
    /// <paramref name="fileNames"/> no language added before took.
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
