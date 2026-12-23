using System.Text.Json;

namespace Oire.Stilion.Coloring;

/// <summary>
/// The languages and grammars a VS Code extension's <c>package.json</c> contributes: what
/// <see cref="GrammarImporter"/> reads from a <c>.vsix</c> package, and what
/// <see cref="ImportedGrammars"/> reads back from the <c>package.json</c> the importer writes in the
/// same shape. Entries that aren't what VS Code reads, such as a grammar with no scope or path, are
/// left out.
/// </summary>
internal sealed class GrammarManifest {
    private GrammarManifest(IReadOnlyList<ManifestLanguage> languages, IReadOnlyList<ManifestGrammar> grammars) {
        Languages = languages;
        Grammars = grammars;
    }

    /// <summary>The languages, in the order they're first declared, entries of the same id merged.</summary>
    public IReadOnlyList<ManifestLanguage> Languages { get; }

    /// <summary>The grammars, in the order they're declared, the first one of each scope alone.</summary>
    public IReadOnlyList<ManifestGrammar> Grammars { get; }

    /// <summary>
    /// The languages a grammar colors, each once, in the order their grammars come: those the
    /// manifest declares, and those it names only in a grammar, such as a grammar for a language
    /// another extension declares, with no name, extensions or file names of their own.
    /// </summary>
    public IReadOnlyList<ManifestLanguage> ColoredLanguages {
        get {
            List<ManifestLanguage> colored = [];
            foreach (var grammar in Grammars) {
                if (grammar.Language is not { } id || colored.Exists(language => language.Id == id)) {
                    continue;
                }

                colored.Add(Languages.FirstOrDefault(language => language.Id == id) ?? new ManifestLanguage(id, null, [], []));
            }

            return colored;
        }
    }

    /// <summary>The grammar <paramref name="languageId"/> is colored with, or null when none colors it.</summary>
    public ManifestGrammar? GrammarOf(string languageId) =>
        Grammars.FirstOrDefault(grammar => grammar.Language == languageId);

    /// <summary>Reads the contributions of <paramref name="manifest"/>, an extension's <c>package.json</c>.</summary>
    public static GrammarManifest Read(JsonElement manifest) {
        if (manifest.ValueKind != JsonValueKind.Object
            || !manifest.TryGetProperty("contributes", out var contributes)
            || contributes.ValueKind != JsonValueKind.Object) {
            return new GrammarManifest([], []);
        }

        return new GrammarManifest(ReadLanguages(contributes), ReadGrammars(contributes));
    }

    /// <summary>The languages of <c>contributes.languages</c>, entries of the same id merged.</summary>
    private static List<ManifestLanguage> ReadLanguages(JsonElement contributes) {
        List<ManifestLanguage> languages = [];
        foreach (var entry in ArrayOf(contributes, "languages")) {
            if (entry.ValueKind != JsonValueKind.Object || StringOf(entry, "id") is not { } id || String.IsNullOrWhiteSpace(id)) {
                continue;
            }

            var name = StringsOf(entry, "aliases").FirstOrDefault(alias => !String.IsNullOrWhiteSpace(alias))?.Trim();
            var extensions = StringsOf(entry, "extensions");
            var fileNames = StringsOf(entry, "filenames");
            var index = languages.FindIndex(language => language.Id == id);
            if (index < 0) {
                languages.Add(new ManifestLanguage(id, name, [.. extensions.Distinct()], [.. fileNames.Distinct()]));
                continue;
            }

            var known = languages[index];
            languages[index] = new ManifestLanguage(
                id,
                known.Name ?? name,
                [.. known.Extensions.Concat(extensions).Distinct()],
                [.. known.FileNames.Concat(fileNames).Distinct()]
            );
        }

        return languages;
    }

    /// <summary>The grammars of <c>contributes.grammars</c> that have a scope and a path, the first of each scope.</summary>
    private static List<ManifestGrammar> ReadGrammars(JsonElement contributes) {
        List<ManifestGrammar> grammars = [];
        foreach (var entry in ArrayOf(contributes, "grammars")) {
            if (entry.ValueKind != JsonValueKind.Object
                || StringOf(entry, "scopeName") is not { Length: > 0 } scope
                || StringOf(entry, "path") is not { Length: > 0 } path
                || grammars.Exists(grammar => grammar.ScopeName == scope)) {
                continue;
            }

            var language = StringOf(entry, "language");
            Dictionary<string, string> embedded = new(StringComparer.Ordinal);
            if (entry.TryGetProperty("embeddedLanguages", out var languages) && languages.ValueKind == JsonValueKind.Object) {
                foreach (var property in languages.EnumerateObject()) {
                    if (property.Value.ValueKind == JsonValueKind.String) {
                        embedded[property.Name] = property.Value.GetString()!;
                    }
                }
            }

            grammars.Add(new ManifestGrammar(
                scope,
                path,
                String.IsNullOrWhiteSpace(language) ? null : language,
                [.. StringsOf(entry, "injectTo").Distinct()],
                embedded
            ));
        }

        return grammars;
    }

    /// <summary>The items of <paramref name="element"/>'s array <paramref name="key"/>, none when it has none.</summary>
    private static IEnumerable<JsonElement> ArrayOf(JsonElement element, string key) {
        if (!element.TryGetProperty(key, out var array) || array.ValueKind != JsonValueKind.Array) {
            yield break;
        }

        foreach (var item in array.EnumerateArray()) {
            yield return item;
        }
    }

    /// <summary>The non-empty strings of <paramref name="element"/>'s array <paramref name="key"/>.</summary>
    private static List<string> StringsOf(JsonElement element, string key) => [
        .. ArrayOf(element, key)
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!)
            .Where(item => item.Length > 0),
    ];

    /// <summary>The string <paramref name="element"/> holds as <paramref name="key"/>, or null.</summary>
    private static string? StringOf(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
