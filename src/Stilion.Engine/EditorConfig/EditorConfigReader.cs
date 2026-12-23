using System.Text;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>
/// Finds and reads the <c>.editorconfig</c> files that apply to a file, as the EditorConfig
/// specification (https://spec.editorconfig.org) says.
/// </summary>
/// <remarks>
/// <para>
/// The search starts in the file's folder and goes up through every folder above it, as far as the
/// root of the file system or a file whose preamble says <c>root = true</c>. It doesn't stop at the
/// workspace's root: a file opened on its own has its own folder for a workspace, and the project's
/// <c>.editorconfig</c> is usually higher up, where every other editor finds it.
/// </para>
/// <para>
/// Pairs are taken from the farthest file to the closest, each file's sections from top to bottom,
/// so closer files and later sections win; a pair valued <c>unset</c> takes away what came before
/// it. A file that isn't there, can't be read, or isn't a file counts as empty. Bad lines and
/// unknown keys are left out, never fatal.
/// </para>
/// </remarks>
public static class EditorConfigReader {
    /// <summary>The name of an EditorConfig file, all lowercase.</summary>
    public const string FileName = ".editorconfig";

    /// <summary>
    /// Reads what the <c>.editorconfig</c> files say about <paramref name="filePath"/>, through
    /// <paramref name="workspace"/>.
    /// </summary>
    /// <param name="workspace">The workspace the files are read through.</param>
    /// <param name="filePath">The file, a full path in the workspace's own form; it needn't be there yet.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <exception cref="OperationCanceledException">The reading was canceled.</exception>
    public static async Task<EditorConfigProperties> ReadAsync(
        IWorkspace workspace,
        string filePath,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(filePath);

        // Each file found, closest first, with the file's path relative to its folder.
        List<(EditorConfigFile File, string RelativePath)> found = [];
        var relativePath = workspace.GetName(filePath);
        var folder = workspace.GetParent(filePath);
        while (folder is not null) {
            var file = await TryReadAsync(workspace, workspace.Combine(folder, FileName), cancellationToken)
                .ConfigureAwait(false);
            if (file is not null) {
                found.Add((file, relativePath));
                if (file.IsRoot) {
                    break;
                }
            }

            var parent = workspace.GetParent(folder);
            if (parent is null) {
                break;
            }

            relativePath = workspace.GetName(folder) + "/" + relativePath;
            folder = parent;
        }

        Dictionary<string, string> pairs = new(StringComparer.Ordinal);
        for (var index = found.Count - 1; index >= 0; index--) {
            var (file, path) = found[index];
            Apply(file, path, pairs);
        }

        return pairs.Count == 0 ? EditorConfigProperties.None : EditorConfigProperties.From(pairs);
    }

    /// <summary>
    /// Parses the text of an <c>.editorconfig</c> file, leaving out every line that is none of the
    /// specification's.
    /// </summary>
    /// <param name="text">The file's text, its lines ended with LF or CRLF.</param>
    public static EditorConfigFile Parse(string text) {
        ArgumentNullException.ThrowIfNull(text);

        var isRoot = false;
        List<EditorConfigSection> sections = [];
        List<KeyValuePair<string, string>>? pairs = null;
        foreach (var rawLine in text.TrimStart('\uFEFF').Split('\n')) {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] is ';' or '#') {
                continue;
            }

            if (line.Length >= 2 && line[0] == '[' && line[^1] == ']') {
                pairs = [];
                sections.Add(new EditorConfigSection(new EditorConfigGlob(line[1..^1]), pairs));
                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0) {
                // No key: not a line of the specification's.
                continue;
            }

            var key = line[..equals].Trim().ToLowerInvariant();
            var value = line[(equals + 1)..].Trim();
            if (pairs is not null) {
                pairs.Add(new KeyValuePair<string, string>(key, value));
            } else if (key == "root") {
                // The preamble's only pair; root = false, or anything else, keeps searching.
                isRoot = value.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
        }

        return new EditorConfigFile(isRoot, sections);
    }

    /// <summary>
    /// Applies the pairs of <paramref name="file"/>'s sections that match <paramref name="relativePath"/>
    /// over <paramref name="pairs"/>, top to bottom; <c>unset</c> takes a pair away.
    /// </summary>
    private static void Apply(EditorConfigFile file, string relativePath, Dictionary<string, string> pairs) {
        foreach (var section in file.Sections) {
            if (!section.Glob.IsMatch(relativePath)) {
                continue;
            }

            foreach (var (key, value) in section.Pairs) {
                if (value.Equals("unset", StringComparison.OrdinalIgnoreCase)) {
                    pairs.Remove(key);
                } else {
                    pairs[key] = value;
                }
            }
        }
    }

    /// <summary>Reads and parses the <c>.editorconfig</c> at <paramref name="path"/>; null when there's none to read.</summary>
    private static async Task<EditorConfigFile?> TryReadAsync(
        IWorkspace workspace,
        string path,
        CancellationToken cancellationToken
    ) {
        byte[] bytes;
        try {
            bytes = await workspace.ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
        } catch (WorkspaceException) {
            // Not there, not a file, or not readable: as if the folder had none.
            return null;
        }

        // UTF-8, as the specification says; bytes that aren't become U+FFFD and match nothing.
        return Parse(Encoding.UTF8.GetString(bytes));
    }
}
