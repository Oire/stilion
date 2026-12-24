namespace Oire.Stilion.Engine.Ignoring;

/// <summary>
/// The patterns of one source, a <c>.gitignore</c> file, <c>.git/info/exclude</c> or the exclude
/// settings, with the folder they're relative to.
/// </summary>
/// <param name="Folder">The folder the patterns are relative to, in the workspace's own path form.</param>
/// <param name="Patterns">The patterns, in the order of their lines: the last that matches decides.</param>
public sealed record IgnoreFile(string Folder, IReadOnlyList<IgnorePattern> Patterns) {
    /// <summary>
    /// The last of the patterns that matches <paramref name="relativePath"/>, itself, leaving its folders aside; null for
    /// none.
    /// </summary>
    /// <param name="relativePath">The path from <see cref="Folder"/>, with <c>/</c> between its parts.</param>
    /// <param name="isFolder">Whether the path names a folder (or a link to one).</param>
    /// <param name="ignoreCase">Whether letter case is ignored.</param>
    public IgnorePattern? FindLast(string relativePath, bool isFolder, bool ignoreCase) {
        for (var i = Patterns.Count - 1; i >= 0; i--) {
            if (Patterns[i].Matches(relativePath, isFolder, ignoreCase)) {
                return Patterns[i];
            }
        }

        return null;
    }
}
