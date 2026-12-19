using System.Text.Json;
using Serilog;

namespace Oire.Punctum.Coloring;

/// <summary>
/// The languages and grammars imported into the grammars folder (<see cref="Utils.AppFolders.Grammars"/>),
/// as <see cref="GrammarImporter"/> wrote them: a folder for each extension, holding a
/// <c>package.json</c> in VS Code's shape and the grammars it names, each as strict JSON.
/// </summary>
/// <remarks>
/// The extensions' folders are read in alphabetical order, and the first one with a grammar of a
/// scope gives it. An extension's folder that can't be read, or a grammar whose file is missing, is
/// logged and left out, never fatal. A folder whose name starts with a dot is the importer's work in
/// progress, or what it left when it couldn't finish: it's never read, and taken away.
/// </remarks>
internal sealed class ImportedGrammars {
    private ImportedGrammars(
        IReadOnlyList<ImportedLanguage> languages,
        IReadOnlyDictionary<string, string> filesByScope,
        IReadOnlyDictionary<string, IReadOnlyList<string>> injectionsByTarget
    ) {
        Languages = languages;
        FilesByScope = filesByScope;
        InjectionsByTarget = injectionsByTarget;
    }

    /// <summary>Nothing imported.</summary>
    public static ImportedGrammars Empty { get; } = new([], new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>());

    /// <summary>The imported languages, each with a grammar, by folder then in their extension's order.</summary>
    public IReadOnlyList<ImportedLanguage> Languages { get; }

    /// <summary>The file of each imported grammar, by its scope.</summary>
    public IReadOnlyDictionary<string, string> FilesByScope { get; }

    /// <summary>The scopes of the imported grammars that inject themselves into a grammar, by that grammar's scope.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> InjectionsByTarget { get; }

    /// <summary>Reads what is imported into <paramref name="folder"/>.</summary>
    /// <param name="folder">The grammars folder.</param>
    /// <param name="logger">Where what can't be read is logged.</param>
    public static ImportedGrammars Read(string folder, ILogger logger) {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(logger);

        List<string> extensions;
        try {
            extensions = [.. Directory.EnumerateDirectories(folder).Order(StringComparer.OrdinalIgnoreCase)];
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to list the imported grammars in {Folder}", folder);
            return Empty;
        }

        List<ImportedLanguage> languages = [];
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        Dictionary<string, List<string>> injections = new(StringComparer.Ordinal);
        foreach (var extension in extensions) {
            if (Path.GetFileName(extension).StartsWith('.')) {
                GrammarImporter.TryDelete(extension, logger);
                continue;
            }

            GrammarManifest manifest;
            try {
                using var document = JsonDocument.Parse(
                    File.ReadAllText(Path.Combine(extension, GrammarImporter.ManifestFileName)),
                    VsixPackage.JsonOptions
                );
                manifest = GrammarManifest.Read(document.RootElement);
            } catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) {
                logger.Warning(error, "Unable to read the imported extension {Folder}; it's left out", extension);
                continue;
            }

            HashSet<string> found = new(StringComparer.Ordinal);
            foreach (var grammar in manifest.Grammars) {
                // The importer names each grammar's file alone, beside the manifest.
                var name = VsixPackage.Normalize(grammar.Path);
                var file = name is null || name.Contains('/', StringComparison.Ordinal) ? null : Path.Combine(extension, name);
                if (file is null || !File.Exists(file)) {
                    logger.Warning("The imported grammar {Scope} in {Folder} has no file {Path}; it's left out", grammar.ScopeName, extension, grammar.Path);
                    continue;
                }

                if (!files.TryAdd(grammar.ScopeName, file)) {
                    logger.Warning("The imported grammar {Scope} in {Folder} was imported from another extension first; it's left out", grammar.ScopeName, extension);
                    continue;
                }

                found.Add(grammar.ScopeName);
                foreach (var target in grammar.InjectTo) {
                    if (!injections.TryGetValue(target, out var scopes)) {
                        scopes = [];
                        injections.Add(target, scopes);
                    }

                    scopes.Add(grammar.ScopeName);
                }
            }

            foreach (var language in manifest.ColoredLanguages) {
                if (manifest.GrammarOf(language.Id) is { } grammar && found.Contains(grammar.ScopeName)) {
                    languages.Add(new ImportedLanguage(language.Id, language.Name, grammar.ScopeName, extension, language.Extensions, language.FileNames));
                }
            }
        }

        return new ImportedGrammars(
            languages,
            files,
            injections.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<string>)entry.Value, StringComparer.Ordinal)
        );
    }
}
