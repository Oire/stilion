using System.Text.Encodings.Web;
using System.Text.Json;
using Oire.Stilion.Utils;
using Serilog;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Coloring;

/// <summary>
/// Imports the languages and grammars of a VS Code extension, a <c>.vsix</c> package, into a folder of
/// its own in the grammars folder (<see cref="Utils.AppFolders.Grammars"/>): its
/// <c>contributes.languages</c> (id, aliases, extensions, file names) and <c>contributes.grammars</c>
/// (language, scope, path, embedded languages, the grammars it injects into), and each grammar's file.
/// </summary>
/// <remarks>
/// <para>
/// Each grammar is written as strict JSON, its scope as the manifest gives it, beside a
/// <c>package.json</c> of VS Code's shape that names only what Stilion reads (<see cref="GrammarManifest"/>).
/// A grammar written as an XML property list, a <c>.tmLanguage</c> file, is turned into JSON
/// (<see cref="PlistConverter"/>), since TextMateSharp reads only JSON until a release has
/// danipen/TextMateSharp#154; one in YAML, or any other form, can't be imported. Every grammar is
/// loaded through TextMateSharp, and a line tokenized with it, before anything is written.
/// </para>
/// <para>
/// A package is untrusted. Only its <c>extension/package.json</c> and the grammar files it names are
/// read, each within a size cap; a path that leads out of the extension, or names a drive, reads
/// nothing; the files are written under names Stilion makes, never the package's; and nothing in it
/// is ever run.
/// </para>
/// <para>
/// What can't be imported throws an <see cref="InvalidDataException"/> whose message is one sentence
/// for the user, such as "notes.vsix has no grammars.", and nothing of the extension is written.
/// </para>
/// </remarks>
internal sealed class GrammarImporter {
    /// <summary>The manifest in each imported extension's folder.</summary>
    internal const string ManifestFileName = "package.json";

    /// <summary>The extension of each imported grammar's file.</summary>
    internal const string GrammarExtension = ".tmLanguage.json";

    /// <summary>The most one grammar's file may hold, in bytes; VS Code's largest is under 1 MB.</summary>
    internal const long MaxGrammarLength = 8 * 1024 * 1024;

    /// <summary>The most an extension's grammars may hold together, in characters.</summary>
    internal const long MaxTotalLength = 32 * 1024 * 1024;

    /// <summary>The most grammars an extension may bring.</summary>
    internal const int MaxGrammarCount = 64;

    /// <summary>The longest name an extension's folder is given.</summary>
    private const int MaxFolderNameLength = 100;

    /// <summary>The start of the name of a folder being written or deleted, which the catalog never reads.</summary>
    private const char WorkFolderMark = '.';

    /// <summary>
    /// A line each grammar tokenizes before it's written, with what most languages' rules match:
    /// TextMateSharp compiles a rule's patterns only when it first tokenizes with them.
    /// </summary>
    private const string ProbeLine = "a = b(\"c\", 'd', 1.5) { e[0]; } // f /* g */ # h <i> -- j % k";

    /// <summary>How long the probe line may take: far more than any grammar needs.</summary>
    private static readonly TimeSpan ProbeTimeLimit = TimeSpan.FromSeconds(5);

    /// <summary>How a grammar's JSON is read: as VS Code allows, nested as deep as a grammar may.</summary>
    private static readonly JsonDocumentOptions GrammarJsonOptions = new() {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = PlistConverter.MaxDepth,
    };

    /// <summary>Writes JSON as TextMateSharp's reader takes it: letters outside ASCII as they are.</summary>
    private static readonly JsonWriterOptions WriterOptions = new() {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        MaxDepth = PlistConverter.MaxDepth + 1,
    };

    private readonly GrammarCatalog catalog;
    private readonly string folder;
    private readonly ILogger logger;

    /// <summary>Imports into <paramref name="folder"/>.</summary>
    /// <param name="catalog">Proves each grammar loads, and names a language the extension gives no name.</param>
    /// <param name="folder">The grammars folder; it exists.</param>
    /// <param name="logger">Where what's left behind is logged; the app's logger when null.</param>
    public GrammarImporter(GrammarCatalog catalog, string folder, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        this.catalog = catalog;
        this.folder = folder;
        this.logger = (logger ?? Log.Logger).ForContext<GrammarImporter>();
    }

    /// <summary>
    /// Imports the extension package at <paramref name="path"/>. An extension imported before under
    /// the same publisher and name is replaced.
    /// </summary>
    /// <returns>The names of the languages imported, such as Elixir.</returns>
    /// <exception cref="InvalidDataException">
    /// The file isn't an extension, or has no grammar, or a grammar it names isn't there, is too large,
    /// isn't a grammar Stilion reads, or doesn't load: the message says which, for the user.
    /// </exception>
    /// <exception cref="IOException">A file couldn't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written.</exception>
    public IReadOnlyList<string> Import(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var shownName = Path.GetFileName(path);
        VsixPackage package;
        try {
            package = VsixPackage.Open(path);
        } catch (InvalidDataException error) {
            // TRANSLATORS: {0} is a file's name, such as "python.vsix".
            throw new InvalidDataException(_("{0} isn't a VS Code extension.", shownName), error);
        }

        using (package) {
            var manifest = GrammarManifest.Read(package.Manifest);
            if (manifest.Grammars.Count == 0) {
                // TRANSLATORS: {0} is the file name of a VS Code extension. A grammar is the file that says how to
                // color a programming language.
                throw new InvalidDataException(_("{0} has no grammars.", shownName));
            }

            if (manifest.Grammars.Count > MaxGrammarCount) {
                // TRANSLATORS: {0} is the file name of a VS Code extension.
                throw new InvalidDataException(_("{0} has more grammars than Stilion imports.", shownName));
            }

            var languages = manifest.ColoredLanguages;
            if (languages.Count == 0) {
                // TRANSLATORS: {0} is the file name of a VS Code extension; the language is a programming language.
                throw new InvalidDataException(_("{0} has no language with a grammar.", shownName));
            }

            Dictionary<string, byte[]> grammars = new(StringComparer.Ordinal);
            Dictionary<string, string> shownNames = new(StringComparer.Ordinal);
            long total = 0;
            foreach (var grammar in manifest.Grammars) {
                var grammarName = Path.GetFileName(grammar.Path.Replace('\\', '/').TrimEnd('/'));
                var location = VsixPackage.Normalize(grammar.Path);
                var text = (location is null ? null : package.ReadText(location, MaxGrammarLength))
                    // TRANSLATORS: {0} is the file name of a VS Code extension, {1} the path of the grammar inside
                    // it.
                    ?? throw new InvalidDataException(_("{0} lists a grammar that isn't in it: {1}.", shownName, grammar.Path));
                total += text.Length;
                if (total > MaxTotalLength) {
                    // TRANSLATORS: {0} is the file name of a VS Code extension.
                    throw new InvalidDataException(_("The grammars of {0} are too large to import.", shownName));
                }

                grammars.Add(grammar.ScopeName, ToJson(text, grammarName, grammar.ScopeName));
                shownNames.Add(grammar.ScopeName, grammarName);
            }

            Prove(manifest, grammars, shownNames, shownName);
            var names = languages
                .Select(language => language.Name ?? catalog.FindLanguageById(language.Id)?.Name ?? language.Id)
                .ToList();
            Write(FolderNameOf(package.Manifest, path), manifest, languages, grammars);
            return names;
        }
    }

    /// <summary>
    /// The name of an extension's folder: its publisher and name, as VS Code names it, such as
    /// <c>elixir-lsp.elixir-ls</c>, or the package's file name when the manifest has neither, with
    /// each character a folder's name can't hold as <c>_</c>.
    /// </summary>
    internal static string FolderNameOf(JsonElement manifest, string packagePath) {
        var publisher = StringOf(manifest, "publisher");
        var name = StringOf(manifest, "name");
        var folderName = !String.IsNullOrWhiteSpace(name)
            ? (String.IsNullOrWhiteSpace(publisher) ? name : publisher + "." + name)
            : Path.GetFileNameWithoutExtension(packagePath);

        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string([.. folderName.Select(character => Array.IndexOf(invalid, character) >= 0 ? '_' : character)])
            .Trim()
            .Trim(WorkFolderMark, ' ');
        if (safe.Length > MaxFolderNameLength) {
            safe = safe[..MaxFolderNameLength].TrimEnd(WorkFolderMark, ' ');
        }

        if (safe.Length == 0) {
            return "extension";
        }

        return DeviceNames.Avoid(safe);
    }

    /// <summary>
    /// The name of the file a grammar of <paramref name="scope"/> is written to, with each character a
    /// file's name can't hold as <c>_</c>.
    /// </summary>
    internal static string FileNameOf(string scope) {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string([.. scope.Select(character => Array.IndexOf(invalid, character) >= 0 ? '_' : character)])
            .Trim()
            .Trim(WorkFolderMark);
        return (name.Length == 0 ? "grammar" : name) + GrammarExtension;
    }

    /// <summary>
    /// Deletes the imported extension's <paramref name="extensionFolder"/>: renamed first, so the catalog
    /// never reads it half deleted, then deleted, what can't be deleted at once logged and left for
    /// the next start.
    /// </summary>
    /// <exception cref="IOException">The folder couldn't be renamed, such as when a file in it is open.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be renamed.</exception>
    internal static void Delete(string extensionFolder, ILogger logger) {
        ArgumentException.ThrowIfNullOrEmpty(extensionFolder);
        ArgumentNullException.ThrowIfNull(logger);

        var parent = Path.GetDirectoryName(Path.GetFullPath(extensionFolder))
            ?? throw new ArgumentException("The folder has no parent.", nameof(extensionFolder));
        var doomed = Path.Combine(parent, WorkFolderName("remove"));
        Directory.Move(extensionFolder, doomed);
        TryDelete(doomed, logger);
    }

    /// <summary>Deletes <paramref name="workFolder"/> and what it holds, or logs why it couldn't.</summary>
    internal static void TryDelete(string workFolder, ILogger logger) {
        try {
            Directory.Delete(workFolder, recursive: true);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to delete {Folder}; it's tried again at the next start", workFolder);
        }
    }

    /// <summary>The name of a folder the importer works in, which the catalog never reads.</summary>
    private static string WorkFolderName(string purpose) => $"{WorkFolderMark}{purpose}-{Guid.NewGuid():N}";

    /// <summary>
    /// <paramref name="text"/>, a grammar's file named <paramref name="grammarName"/> in JSON or as a
    /// property list, as strict UTF-8 JSON whose scope is <paramref name="scope"/>, the manifest's.
    /// </summary>
    /// <exception cref="InvalidDataException">It isn't in either form, or isn't a TextMate grammar.</exception>
    private static byte[] ToJson(string text, string grammarName, string scope) {
        var start = text.AsSpan().TrimStart("\uFEFF \t\r\n");
        JsonDocument document;
        if (start.StartsWith('<')) {
            try {
                document = JsonDocument.Parse(PlistConverter.ToJson(text), GrammarJsonOptions);
            } catch (Exception error) when (error is JsonException or InvalidDataException) {
                throw NotAGrammar(grammarName, error);
            }
        } else if (start.StartsWith('{') || start.StartsWith('/')) {
            // An object, or a comment before it.
            try {
                document = JsonDocument.Parse(text, GrammarJsonOptions);
            } catch (JsonException error) {
                throw NotAGrammar(grammarName, error);
            }
        } else {
            // YAML, which some extensions' sources use, is turned into JSON or a property list before they're packaged.
            // TRANSLATORS: {0} is the grammar's file name. "Property list" is Apple's XML format, plist.
            throw new InvalidDataException(_("Stilion reads grammars in JSON or as property lists, and {0} is neither.", grammarName));
        }

        using (document) {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !(root.TryGetProperty("patterns", out JsonElement _)
                    || root.TryGetProperty("repository", out JsonElement _)
                    || root.TryGetProperty("injectionSelector", out JsonElement _))) {
                throw NotAGrammar(grammarName, null);
            }

            using MemoryStream stream = new();
            using (Utf8JsonWriter writer = new(stream, WriterOptions)) {
                writer.WriteStartObject();
                writer.WriteString("scopeName", scope);
                foreach (var property in root.EnumerateObject()) {
                    if (property.Name != "scopeName") {
                        property.WriteTo(writer);
                    }
                }

                writer.WriteEndObject();
            }

            return stream.ToArray();
        }
    }

    /// <summary>The message for a file that isn't a grammar.</summary>
    private static InvalidDataException NotAGrammar(string grammarName, Exception? error) =>
        // TRANSLATORS: {0} is a file's name. TextMate is a program's name.
        new(_("{0} isn't a TextMate grammar.", grammarName), error);

    /// <summary>
    /// Loads each grammar of <paramref name="grammars"/> through TextMateSharp, with what it includes
    /// and what injects into it, and tokenizes <see cref="ProbeLine"/> with it.
    /// </summary>
    /// <exception cref="InvalidDataException">A grammar doesn't load or tokenize; the message names it.</exception>
    private void Prove(
        GrammarManifest manifest,
        Dictionary<string, byte[]> grammars,
        Dictionary<string, string> shownNames,
        string shownName
    ) {
        Dictionary<string, IReadOnlyList<string>> injections = new(StringComparer.Ordinal);
        foreach (var grammar in manifest.Grammars) {
            foreach (var target in grammar.InjectTo) {
                injections[target] = [.. injections.GetValueOrDefault(target) ?? [], grammar.ScopeName];
            }
        }

        var registry = catalog.CreateRegistry(grammars, injections);
        foreach (var scope in grammars.Keys) {
            try {
                var grammar = registry.LoadGrammar(scope)
                    ?? throw new InvalidOperationException($"TextMateSharp loaded no grammar of {scope}.");
                grammar.TokenizeLine(ProbeLine, null, ProbeTimeLimit);
            } catch (Exception error) when (error is not OutOfMemoryException) {
                // TRANSLATORS: {0} is the grammar's file name, {1} the file name of the extension it comes in.
                throw new InvalidDataException(_("Stilion couldn't load the grammar {0} in {1}.", shownNames[scope], shownName), error);
            }
        }
    }

    /// <summary>
    /// Writes the extension into a folder named <paramref name="folderName"/>: each grammar's file,
    /// and a manifest naming <paramref name="languages"/> and the grammars. The folder is written
    /// under a name of its own first, then put in place of the one imported before, if any, so the
    /// catalog never reads an extension half written.
    /// </summary>
    private void Write(
        string folderName,
        GrammarManifest manifest,
        IReadOnlyList<ManifestLanguage> languages,
        Dictionary<string, byte[]> grammars
    ) {
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase) { ManifestFileName };
        foreach (var scope in grammars.Keys) {
            var name = FileNameOf(scope);
            for (var number = 2; !taken.Add(name); number++) {
                name = FileNameOf(scope)[..^GrammarExtension.Length] + $"-{number}{GrammarExtension}";
            }

            files.Add(scope, name);
        }

        var final = Path.Combine(folder, folderName);
        var temporary = Path.Combine(folder, WorkFolderName("import"));
        Directory.CreateDirectory(temporary);
        try {
            foreach (var (scope, json) in grammars) {
                File.WriteAllBytes(Path.Combine(temporary, files[scope]), json);
            }

            File.WriteAllBytes(Path.Combine(temporary, ManifestFileName), ManifestJson(folderName, manifest, languages, files));
            if (!Directory.Exists(final)) {
                Directory.Move(temporary, final);
                return;
            }

            var old = Path.Combine(folder, WorkFolderName("remove"));
            Directory.Move(final, old);
            try {
                Directory.Move(temporary, final);
            } catch {
                Directory.Move(old, final);
                throw;
            }

            TryDelete(old, logger);
        } catch {
            if (Directory.Exists(temporary)) {
                TryDelete(temporary, logger);
            }

            throw;
        }
    }

    /// <summary>The manifest written beside the grammars, in VS Code's shape, with only what Stilion reads.</summary>
    private static byte[] ManifestJson(
        string folderName,
        GrammarManifest manifest,
        IReadOnlyList<ManifestLanguage> languages,
        Dictionary<string, string> files
    ) {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Encoder = WriterOptions.Encoder, Indented = true })) {
            writer.WriteStartObject();
            writer.WriteString("name", folderName);
            writer.WriteStartObject("contributes");
            writer.WriteStartArray("languages");
            foreach (var language in languages) {
                writer.WriteStartObject();
                writer.WriteString("id", language.Id);
                if (language.Name is { } name) {
                    WriteStrings(writer, "aliases", [name]);
                }

                WriteStrings(writer, "extensions", language.Extensions);
                WriteStrings(writer, "filenames", language.FileNames);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("grammars");
            foreach (var grammar in manifest.Grammars) {
                writer.WriteStartObject();
                if (grammar.Language is { } language) {
                    writer.WriteString("language", language);
                }

                writer.WriteString("scopeName", grammar.ScopeName);
                writer.WriteString("path", "./" + files[grammar.ScopeName]);
                if (grammar.InjectTo.Count > 0) {
                    WriteStrings(writer, "injectTo", grammar.InjectTo);
                }

                if (grammar.EmbeddedLanguages.Count > 0) {
                    writer.WriteStartObject("embeddedLanguages");
                    foreach (var (scope, embedded) in grammar.EmbeddedLanguages) {
                        writer.WriteString(scope, embedded);
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>Writes <paramref name="values"/> as the array <paramref name="key"/>.</summary>
    private static void WriteStrings(Utf8JsonWriter writer, string key, IEnumerable<string> values) {
        writer.WriteStartArray(key);
        foreach (var value in values) {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    /// <summary>The string <paramref name="element"/> holds as <paramref name="key"/>, or null.</summary>
    private static string? StringOf(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
