using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Oire.Punctum.Coloring;

/// <summary>
/// A VS Code extension package, a <c>.vsix</c> file: a zip archive whose <c>extension</c> folder holds
/// the extension's <c>package.json</c> (<see cref="Manifest"/>) and the files it names, such as color
/// themes and grammars, read through <see cref="ReadText"/>. Disposing it closes the file.
/// </summary>
/// <remarks>
/// Paths inside the package are the manifest's, relative to the <c>extension</c> folder, such as
/// <c>./themes/dark.json</c>, with <c>/</c> between folders; <see cref="Resolve"/> finds a path one
/// of its files names relative to that file.
/// </remarks>
internal sealed class VsixPackage: IDisposable {
    /// <summary>The folder of the archive the extension is in.</summary>
    private const string ExtensionFolder = "extension/";

    /// <summary>The extension's manifest, in <see cref="ExtensionFolder"/>.</summary>
    private const string ManifestName = "package.json";

    private readonly ZipArchive archive;
    private readonly JsonDocument manifest;

    private VsixPackage(ZipArchive archive, JsonDocument manifest) {
        this.archive = archive;
        this.manifest = manifest;
    }

    /// <summary>
    /// How VS Code's JSON files are read: with comments and trailing commas, which VS Code allows in
    /// its manifests, themes and grammars.
    /// </summary>
    public static JsonDocumentOptions JsonOptions { get; } = new() {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>The extension's <c>package.json</c>, its root element.</summary>
    public JsonElement Manifest => manifest.RootElement;

    /// <summary>Opens the package at <paramref name="path"/> and reads its manifest.</summary>
    /// <exception cref="InvalidDataException">
    /// The file isn't a zip archive, or holds no <c>extension/package.json</c> with a JSON object in it.
    /// </exception>
    /// <exception cref="IOException">The file couldn't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be opened.</exception>
    public static VsixPackage Open(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var archive = ZipFile.OpenRead(path);
        try {
            var text = ReadEntry(archive, ExtensionFolder + ManifestName)
                ?? throw new InvalidDataException("The package has no extension/package.json.");
            JsonDocument manifest;
            try {
                manifest = JsonDocument.Parse(text, JsonOptions);
            } catch (JsonException error) {
                throw new InvalidDataException("The package's package.json isn't JSON.", error);
            }

            if (manifest.RootElement.ValueKind != JsonValueKind.Object) {
                manifest.Dispose();
                throw new InvalidDataException("The package's package.json isn't a JSON object.");
            }

            return new VsixPackage(archive, manifest);
        } catch {
            archive.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The text of the file at <paramref name="path"/> in the extension, read as UTF-8, or null when
    /// the package has no such file or the path leads out of the extension's folder.
    /// </summary>
    /// <param name="path">The file's path, relative to the extension's folder, such as <c>./themes/dark.json</c>.</param>
    public string? ReadText(string path) {
        ArgumentNullException.ThrowIfNull(path);

        return Normalize(path) is { } normalized ? ReadEntry(archive, ExtensionFolder + normalized) : null;
    }

    /// <summary>
    /// The path of the file <paramref name="relative"/> names, written in the extension's file at
    /// <paramref name="from"/>, such as a theme's <c>include</c>: relative to that file's folder.
    /// </summary>
    /// <param name="from">The path of the file that names it, relative to the extension's folder.</param>
    /// <param name="relative">The path it names, relative to its own folder.</param>
    public static string Resolve(string from, string relative) {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(relative);

        var slash = from.Replace('\\', '/').LastIndexOf('/');
        return slash < 0 ? relative : from[..(slash + 1)] + relative;
    }

    /// <summary>
    /// <paramref name="path"/> with its <c>.</c> and <c>..</c> taken out and <c>/</c> between its
    /// folders, or null when it leads out of the extension's folder.
    /// </summary>
    internal static string? Normalize(string path) {
        List<string> parts = [];
        foreach (var part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)) {
            if (part == ".") {
                continue;
            }

            if (part == "..") {
                if (parts.Count == 0) {
                    return null;
                }

                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(part);
        }

        return parts.Count == 0 ? null : String.Join('/', parts);
    }

    /// <inheritdoc/>
    public void Dispose() {
        manifest.Dispose();
        archive.Dispose();
    }

    /// <summary>
    /// The text of the archive's entry named <paramref name="name"/>, its case as written or, failing
    /// that, any case, as VS Code finds files on Windows; null when there's none.
    /// </summary>
    private static string? ReadEntry(ZipArchive archive, string name) {
        var entry = archive.GetEntry(name)
            ?? archive.Entries.FirstOrDefault(entry => String.Equals(entry.FullName, name, StringComparison.OrdinalIgnoreCase));
        if (entry is null) {
            return null;
        }

        using var stream = entry.Open();
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
