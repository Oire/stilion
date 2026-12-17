using TextMateSharp.Grammars;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Oire.Punctum.Coloring;

/// <summary>
/// The grammars and themes bundled in <c>TextMateSharp.Grammars</c>, the ones VS Code ships: finds
/// the grammar for a file extension and loads a theme.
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

    private readonly RegistryOptions options;
    private readonly Registry registry;

    /// <summary>Reads the bundled grammar packages.</summary>
    public GrammarCatalog() {
        // The registry needs a theme of its own to start with; tokens are colored through the
        // theme LoadTheme returns, never through this one.
        options = new RegistryOptions(ThemeName.LightPlus);
        registry = new Registry(options);
    }

    /// <summary>The TextMate scope of the grammar for files with <paramref name="extension"/>.</summary>
    /// <param name="extension">
    /// The extension with its dot, as <see cref="Path.GetExtension(String)"/> gives it; any case.
    /// </param>
    /// <returns>The scope, such as <c>source.cs</c>, or null when no bundled grammar takes the extension.</returns>
    public string? FindScope(string extension) {
        ArgumentNullException.ThrowIfNull(extension);

        if (extension.Length < 2 || extension[0] != '.') {
            return null;
        }

        // Through the language rather than RegistryOptions.GetScopeByExtension, which knows nothing
        // of FileScopeByLanguage; before TextMateSharp 3.0.2 it also returned the first grammar of
        // the package the language is in, not the language's own (.cpp got source.c).
        var language = options.GetLanguageByExtension(extension);
        if (language is null) {
            return null;
        }

        return FileScopeByLanguage.TryGetValue(language.Id, out var scope)
            ? scope
            : options.GetScopeByLanguageId(language.Id);
    }

    /// <summary>
    /// The name of the language of files with <paramref name="extension"/>, as VS Code shows it in
    /// its status bar: the language's first alias, such as <c>C#</c>, or its id when it has none.
    /// </summary>
    /// <param name="extension">
    /// The extension with its dot, as <see cref="Path.GetExtension(String)"/> gives it; any case.
    /// </param>
    /// <returns>The name, or null when no bundled language takes the extension.</returns>
    public string? FindLanguageName(string extension) {
        ArgumentNullException.ThrowIfNull(extension);

        if (extension.Length < 2 || extension[0] != '.') {
            return null;
        }

        var language = options.GetLanguageByExtension(extension);
        if (language is null) {
            return null;
        }

        return language.Aliases is [var alias, ..] && !String.IsNullOrEmpty(alias) ? alias : language.Id;
    }

    /// <summary>Loads the grammar for files with <paramref name="extension"/>.</summary>
    /// <param name="extension">The extension with its dot; any case.</param>
    /// <returns>The grammar, or null when no bundled grammar takes the extension.</returns>
    public IGrammar? FindGrammar(string extension) {
        var scope = FindScope(extension);

        return scope is null ? null : registry.LoadGrammar(scope);
    }

    /// <summary>
    /// Loads one of the bundled themes, such as <see cref="ThemeName.LightPlus"/> or
    /// <see cref="ThemeName.DarkPlus"/>.
    /// </summary>
    /// <param name="name">The theme.</param>
    /// <returns>The theme's colors.</returns>
    /// <exception cref="InvalidOperationException">The theme isn't bundled.</exception>
    public ThemeColors LoadTheme(ThemeName name) {
        var rawTheme = options.LoadTheme(name)
            ?? throw new InvalidOperationException($"The theme {name} isn't bundled with TextMateSharp.Grammars.");

        return new ThemeColors(Theme.CreateFromRawTheme(rawTheme, options));
    }
}
