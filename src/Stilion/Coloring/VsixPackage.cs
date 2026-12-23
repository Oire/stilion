using System.IO.Compression;
using System.Text;
using System.Text.Json;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Coloring;

/// <summary>
/// A VS Code extension package, a <c>.vsix</c> file: a zip archive whose <c>extension</c> folder holds
/// the extension's <c>package.json</c> (<see cref="Manifest"/>) and the files it names, such as color
/// themes and grammars, read through <see cref="ReadText"/>. Disposing it closes the file.
/// </summary>
/// <remarks>
/// Paths inside the package are the manifest's, relative to the <c>extension</c> folder, such as
/// <c>./themes/dark.json</c>, with <c>/</c> between folders; <see cref="Resolve"/> finds a path one
/// of its files names relative to that file. A package is untrusted: nothing in it is ever run, a
/// path that leads out of the extension's folder reads nothing, and a file larger than its cap is
/// refused before it's read.
/// </remarks>
internal sealed class VsixPackage: IDisposable {
    /// <summary>The folder of the archive the extension is in.</summary>
    private const string ExtensionFolder = "extension/";

    /// <summary>The extension's manifest, in <see cref="ExtensionFolder"/>.</summary>
    private const string ManifestName = "package.json";

    /// <summary>The most a manifest may hold, in bytes; the largest VS Code ships are far smaller.</summary>
    internal const long MaxManifestLength = 4 * 1024 * 1024;

    /// <summary>The most a file read with <see cref="ReadText(String)"/> may hold, in bytes.</summary>
    internal const long DefaultMaxFileLength = 16 * 1024 * 1024;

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
    /// The file isn't a zip archive, or holds no <c>extension/package.json</c> with a JSON object in
    /// it, or one larger than <see cref="MaxManifestLength"/>.
    /// </exception>
    /// <exception cref="IOException">The file couldn't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be opened.</exception>
    public static VsixPackage Open(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var archive = ZipFile.OpenRead(path);
        try {
            var text = ReadEntry(archive, ExtensionFolder + ManifestName, MaxManifestLength)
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
    /// <exception cref="InvalidDataException">The file is larger than <see cref="DefaultMaxFileLength"/>; the message says so, for the user.</exception>
    public string? ReadText(string path) => ReadText(path, DefaultMaxFileLength);

    /// <summary>
    /// The text of the file at <paramref name="path"/> in the extension, read as UTF-8, or null when
    /// the package has no such file or the path leads out of the extension's folder.
    /// </summary>
    /// <param name="path">The file's path, relative to the extension's folder, such as <c>./syntaxes/elixir.json</c>.</param>
    /// <param name="maxLength">The most the file may hold, in bytes.</param>
    /// <exception cref="InvalidDataException">The file is larger than <paramref name="maxLength"/>; the message says so, for the user.</exception>
    public string? ReadText(string path, long maxLength) {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);

        return Normalize(path) is { } normalized ? ReadEntry(archive, ExtensionFolder + normalized, maxLength) : null;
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
    /// folders, or null when it leads out of the extension's folder or names a drive, such as
    /// <c>C:</c>, which no path in a package does.
    /// </summary>
    internal static string? Normalize(string path) {
        List<string> parts = [];
        foreach (var part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)) {
            if (part.Contains(':', StringComparison.Ordinal)) {
                return null;
            }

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
    /// <exception cref="InvalidDataException">The entry holds more than <paramref name="maxLength"/> bytes.</exception>
    private static string? ReadEntry(ZipArchive archive, string name, long maxLength) {
        var entry = archive.GetEntry(name)
            ?? archive.Entries.FirstOrDefault(entry => String.Equals(entry.FullName, name, StringComparison.OrdinalIgnoreCase));
        if (entry is null) {
            return null;
        }

        // The size the archive declares first, then what the entry really holds, which may differ
        // in a package made to deceive.
        if (entry.Length > maxLength) {
            throw TooLarge(entry.Name);
        }

        using var stream = entry.Open();
        using MemoryStream bytes = new();
        var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) {
            if (bytes.Length + read > maxLength) {
                throw TooLarge(entry.Name);
            }

            bytes.Write(buffer, 0, read);
        }

        bytes.Position = 0;
        using StreamReader reader = new(bytes, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The message for a file larger than it may be.</summary>
    private static InvalidDataException TooLarge(string fileName) =>
        // TRANSLATORS: {0} is a file's name.
        new(_("{0} is too large to import.", fileName));
}
