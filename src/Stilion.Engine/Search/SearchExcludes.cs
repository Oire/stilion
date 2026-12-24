using Oire.Stilion.Engine.Ignoring;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// The exclude settings, as a search follows them: git patterns, the last that matches a path deciding, so
/// <c>!keep.log</c> after <c>*.log</c> keeps that file, as in the explorer (<see cref="IgnoreRules"/>).
/// </summary>
/// <remarks>
/// ripgrep can't be told to keep a file that another pattern leaves out: it would then find no other file. So it gets
/// only the patterns that nothing after them undoes (<see cref="Globs"/>), and when there are others, the files found are
/// held to all of them here (<see cref="Allows"/>).
/// </remarks>
internal sealed class SearchExcludes {
    private readonly bool ignoreCase;

    /// <summary>Null when <see cref="Globs"/> say all there is to say.</summary>
    private readonly IgnoreFile? patterns;

    /// <summary>Reads the patterns.</summary>
    /// <param name="settings">The patterns, one a setting; a blank one and a comment (<c>#</c>) say nothing.</param>
    /// <param name="ignoreCase">Whether the files' names are the same in upper and lower case, as on Windows.</param>
    public SearchExcludes(IEnumerable<string> settings, bool ignoreCase) {
        ArgumentNullException.ThrowIfNull(settings);

        this.ignoreCase = ignoreCase;
        string[] lines = [
            .. settings.Select(static line => line.Trim()).Where(static line => line.Length > 0 && !line.StartsWith('#')),
        ];
        var lastKept = Array.FindLastIndex(lines, static line => line.StartsWith('!'));
        Globs = lines[(lastKept + 1)..];
        if (lastKept >= 0) {
            patterns = new IgnoreFile(String.Empty, [.. lines.Select(GitIgnoreParser.ParseLine).OfType<IgnorePattern>()]);
        }
    }

    /// <summary>The patterns for ripgrep to leave files out by.</summary>
    public IReadOnlyList<string> Globs { get; }

    /// <summary>
    /// Whether the settings allow a file ripgrep found: neither it nor a folder it's in is excluded.
    /// </summary>
    /// <param name="path">Its path from the searched folder.</param>
    public bool Allows(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (patterns is null) {
            return true;
        }

        var portable = path.Replace(Path.DirectorySeparatorChar, '/');
        for (var end = portable.IndexOf('/'); end >= 0; end = portable.IndexOf('/', end + 1)) {
            if (IsExcluded(portable[..end], isFolder: true)) {
                return false;
            }
        }

        return !IsExcluded(portable, isFolder: false);
    }

    private bool IsExcluded(string path, bool isFolder) =>
        patterns!.FindLast(path, isFolder, ignoreCase) is { IsNegated: false };
}
