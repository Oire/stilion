namespace Oire.Stilion.Search;

/// <summary>The file patterns typed in one of the search page's fields.</summary>
internal static class SearchPatterns {
    /// <summary>
    /// The patterns in <paramref name="text"/>, trimmed, without empty ones. Commas come between them, but for those in
    /// braces, which belong to a pattern: <c>*.{cs,ts}</c>.
    /// </summary>
    /// <param name="text">What was typed.</param>
    /// <param name="hasWindowsPaths">
    /// Whether the files searched are on Windows, where a folder may be typed with <c>\</c>: it becomes <c>/</c>, since
    /// in a pattern it would only take the next character as it is, and <c>src\*.cs</c> would find nothing.
    /// </param>
    public static IReadOnlyList<string> Read(string text, bool hasWindowsPaths) {
        ArgumentNullException.ThrowIfNull(text);

        var typed = hasWindowsPaths ? text.Replace('\\', '/') : text;
        List<string> patterns = [];
        var start = 0;
        var depth = 0;
        for (var index = 0; index <= typed.Length; index++) {
            if (index < typed.Length && (typed[index] != ',' || depth > 0)) {
                depth = typed[index] switch {
                    '{' => depth + 1,
                    '}' => Math.Max(0, depth - 1),
                    _ => depth,
                };
                continue;
            }

            if (typed[start..index].Trim() is { Length: > 0 } pattern) {
                patterns.Add(pattern);
            }

            start = index + 1;
        }

        return patterns;
    }
}
