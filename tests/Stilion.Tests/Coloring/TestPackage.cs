using System.IO.Compression;
using System.Text;

namespace Oire.Stilion.Tests.Coloring;

/// <summary>Writes VS Code extension packages, <c>.vsix</c> files, for tests that import them.</summary>
internal static class TestPackage {
    /// <summary>
    /// The manifest of an extension of one language, <c>punk</c>, named Punk, for <c>.punk</c> files,
    /// colored by <see cref="PunkGrammar"/>.
    /// </summary>
    public const string PunkManifest = """
        {
          "publisher": "oire",
          "name": "punk",
          "contributes": {
            "languages": [ { "id": "punk", "aliases": ["Punk", "punk"], "extensions": [".punk"], "filenames": ["Punkfile"] } ],
            "grammars": [ { "language": "punk", "scopeName": "source.punk", "path": "./syntaxes/punk.tmLanguage.json" } ],
          },
        }
        """;

    /// <summary>
    /// Punk's grammar, as VS Code's are written, with a comment and trailing commas: <c>riff</c> and
    /// <c>chord</c> are control keywords, and <c>#</c> starts a comment.
    /// </summary>
    public const string PunkGrammar = """
        // Punk's grammar.
        {
          "name": "Punk",
          "scopeName": "source.punk",
          "patterns": [
            { "match": "\\b(riff|chord)\\b", "name": "keyword.control.punk" },
            { "include": "#comment" },
          ],
          "repository": {
            "comment": { "match": "#.*$", "name": "comment.line.number-sign.punk" },
          },
        }
        """;

    /// <summary>Writes a package at <paramref name="path"/> holding <paramref name="files"/>, each by its path in the archive.</summary>
    /// <returns><paramref name="path"/>.</returns>
    public static string Write(string path, params (string Path, string Text)[] files) {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entryPath, text) in files) {
            using var stream = archive.CreateEntry(entryPath).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }

        return path;
    }

    /// <summary>Writes Punk's package, <see cref="PunkManifest"/> and <see cref="PunkGrammar"/>, at <paramref name="path"/>.</summary>
    public static string WritePunk(string path) => Write(
        path,
        ("extension/package.json", PunkManifest),
        ("extension/syntaxes/punk.tmLanguage.json", PunkGrammar)
    );
}
