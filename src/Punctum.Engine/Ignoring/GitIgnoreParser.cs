using System.Text;

namespace Oire.Punctum.Engine.Ignoring;

/// <summary>
/// Reads the lines of a <c>.gitignore</c> file, or exclude settings, into <see cref="IgnorePattern"/>s,
/// as git does (<see href="https://git-scm.com/docs/gitignore"/>, and git's <c>dir.c</c>): a blank
/// line and a line starting with <c>#</c> are skipped, trailing spaces are dropped unless a backslash
/// escapes one, <c>!</c> negates, and a backslash before a leading <c>#</c> or <c>!</c> makes it stand
/// for itself.
/// </summary>
public static class GitIgnoreParser {
    /// <summary>
    /// The patterns of a <c>.gitignore</c> file's <paramref name="content"/>, UTF-8 with or without a
    /// byte order mark, in the order of their lines.
    /// </summary>
    public static IReadOnlyList<IgnorePattern> Parse(ReadOnlySpan<byte> content) {
        // git skips a UTF-8 byte order mark at the start.
        var text = Encoding.UTF8.GetString(content.StartsWith("\uFEFF"u8) ? content[3..] : content);
        return Parse(text);
    }

    /// <summary>The patterns of <paramref name="text"/>, one per line, in the order of their lines.</summary>
    public static IReadOnlyList<IgnorePattern> Parse(string text) {
        ArgumentNullException.ThrowIfNull(text);

        List<IgnorePattern> patterns = [];
        foreach (var line in text.Split('\n')) {
            // A line of a file written on Windows ends in "\r\n".
            if (ParseLine(line.EndsWith('\r') ? line[..^1] : line) is { } pattern) {
                patterns.Add(pattern);
            }
        }

        return patterns;
    }

    /// <summary>
    /// The pattern of one line, such as an exclude setting; null for a blank line, a comment, or a
    /// line that matches nothing, such as <c>!</c> or <c>/</c> alone.
    /// </summary>
    public static IgnorePattern? ParseLine(string line) {
        ArgumentNullException.ThrowIfNull(line);

        if (line.StartsWith('#')) {
            return null;
        }

        var pattern = TrimTrailingSpaces(line);
        var isNegated = pattern.StartsWith('!');
        if (isNegated) {
            pattern = pattern[1..];
        }

        var isFolderOnly = pattern.EndsWith('/');
        if (isFolderOnly) {
            pattern = pattern[..^1];
        }

        // No slash before the trailing one: the pattern matches a name at any depth.
        var matchesNameAtAnyDepth = !pattern.Contains('/');
        if (pattern.StartsWith('/')) {
            pattern = pattern[1..];
        }

        return pattern.Length == 0 ? null : new IgnorePattern(pattern, isNegated, isFolderOnly, matchesNameAtAnyDepth);
    }

    /// <summary>
    /// <paramref name="line"/> without its trailing spaces, but for one a backslash escapes, as git's
    /// <c>trim_trailing_spaces</c>; a backslash at the very end keeps the line as it is.
    /// </summary>
    private static string TrimTrailingSpaces(string line) {
        int? lastSpace = null;
        for (var i = 0; i < line.Length; i++) {
            switch (line[i]) {
                case ' ':
                    lastSpace ??= i;
                    break;
                case '\\':
                    i++;
                    if (i >= line.Length) {
                        return line;
                    }

                    lastSpace = null;
                    break;
                default:
                    lastSpace = null;
                    break;
            }
        }

        return lastSpace is { } at ? line[..at] : line;
    }
}
