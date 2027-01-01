using System.Text;
using Oire.Stilion.Engine.EditorConfig;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// The patterns of the only files to search. ripgrep's <c>--glob</c> would find the files <c>.gitignore</c> hides too,
/// so they reach it as a file type instead, which only narrows what its ignore rules leave.
/// </summary>
/// <remarks>
/// A file type sees a file's name alone, and always counts letter case. So ripgrep gets a glob for the name that may
/// be wider than the pattern (<see cref="NameGlobs"/>), and where it can be, the files found are held to the pattern
/// itself (<see cref="Matches"/>).
/// </remarks>
internal sealed class SearchIncludes {
    /// <summary>What <see cref="WidenToName"/> doesn't keep as it is.</summary>
    private const string Widened = @"/[\:";

    /// <summary>Null when <see cref="NameGlobs"/> say all there is to say.</summary>
    private readonly IReadOnlyList<EditorConfigGlob>? globs;

    /// <summary>Reads the patterns.</summary>
    /// <param name="patterns">
    /// Globs as in <c>.gitignore</c>, with <c>{a,b}</c> too: a name at any depth, or a path from the searched folder
    /// when there's a <c>/</c> in it. <c>src/</c> is every file in a folder of that name. A blank one says nothing.
    /// </param>
    /// <param name="ignoreCase">Whether the files' names are the same in upper and lower case, as on Windows.</param>
    public SearchIncludes(IEnumerable<string> patterns, bool ignoreCase) {
        ArgumentNullException.ThrowIfNull(patterns);

        string[] typed = [.. patterns.Where(pattern => !String.IsNullOrWhiteSpace(pattern)).Select(pattern => pattern.Trim())];
        EditorConfigGlob[] all = [.. typed.Select(pattern => new EditorConfigGlob(FilesOf(pattern), ignoreCase))];
        // One that isn't valid, such as [z-a], matches nothing: ripgrep says what's wrong with it, wherever in it that is.
        NameGlobs = [
            .. all.Select((glob, index) => glob.IsValid ? WidenToName(glob.Pattern, ignoreCase) : typed[index]).Distinct(),
        ];
        if (all.Any(glob => glob.Pattern.AsSpan().ContainsAny(Widened))) {
            globs = all;
        }
    }

    /// <summary>
    /// Globs for the name of every file the patterns take, in ripgrep's syntax; none for every file. A pattern that isn't
    /// valid is there as it was typed, and ripgrep refuses it.
    /// </summary>
    public IReadOnlyList<string> NameGlobs { get; }

    /// <summary>Whether the patterns take a file ripgrep found with <see cref="NameGlobs"/>.</summary>
    /// <param name="path">Its path from the searched folder.</param>
    public bool Matches(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (globs is null) {
            return true;
        }

        var portable = path.Replace(Path.DirectorySeparatorChar, '/');
        return globs.Any(glob => glob.IsMatch(portable));
    }

    /// <summary>The pattern of the files in a folder <c>name/</c> stands for; any other as it is.</summary>
    private static string FilesOf(string pattern) {
        if (!pattern.EndsWith('/')) {
            return pattern;
        }

        // As in .gitignore, a slash at the end alone doesn't tie the pattern to the searched folder.
        return pattern.IndexOf('/') == pattern.Length - 1 ? $"**/{pattern}**" : pattern + "**";
    }

    /// <summary>
    /// A glob for the last part of <paramref name="pattern"/>, taking at least what the pattern does: <c>?</c> for a
    /// set and for an escaped character, whose backslash is a separator to ripgrep on Windows, and for a colon, which
    /// ends the name of a file type. A part that isn't a valid glob stays as it was typed, for ripgrep to say what's
    /// wrong with it.
    /// </summary>
    private static string WidenToName(string pattern, bool ignoreCase) {
        var name = pattern[(pattern.LastIndexOf('/') + 1)..];
        StringBuilder result = new();
        var braces = 0;
        for (var index = 0; index < name.Length; index++) {
            var character = name[index];
            switch (character) {
                case '\\':
                    index++;
                    result.Append('?');
                    break;
                case ':':
                    result.Append('?');
                    break;
                case '[':
                    // A "]" just after the "[" or its "!" is in the set.
                    var first = index + 1 < name.Length && name[index + 1] is '!' or '^' ? index + 2 : index + 1;
                    var end = first < name.Length ? name.IndexOf(']', first + 1) : -1;
                    if (end < 0) {
                        return name;
                    }

                    index = end;
                    result.Append('?');
                    break;
                default:
                    if (character == '{') {
                        braces++;
                    } else if (character == '}' && --braces < 0) {
                        // The slash was between the braces, so names of any kind may end the pattern; or it has a
                        // "}" too many.
                        return name.Length < pattern.Length ? "*" : name;
                    }

                    var lower = Char.ToLowerInvariant(character);
                    var upper = Char.ToUpperInvariant(character);
                    if (ignoreCase && lower != upper) {
                        result.Append('[').Append(lower).Append(upper).Append(']');
                    } else {
                        result.Append(character);
                    }

                    break;
            }
        }

        return braces == 0 ? result.ToString() : name;
    }
}
