namespace Oire.Stilion.Engine.Search;

/// <summary>What to start ripgrep with, one argument an item, for <c>ProcessStartInfo.ArgumentList</c>.</summary>
internal static class RipgrepArguments {
    /// <summary>The name of the file type the included files are given. Only letters and digits may be in it.</summary>
    private const string IncludedType = "stilion";

    /// <summary>
    /// The arguments of a search in the current folder, whose results <see cref="RipgrepJsonParser"/> reads.
    /// </summary>
    /// <param name="query">What to search for, its included files aside.</param>
    /// <param name="includes">The query's included files.</param>
    /// <param name="excludes">The patterns of the files the settings leave out.</param>
    /// <param name="ignoreCase">Whether the files' names are the same in upper and lower case, as on Windows.</param>
    public static IReadOnlyList<string> ForSearch(
        SearchQuery query,
        SearchIncludes includes,
        IReadOnlyList<string> excludes,
        bool ignoreCase
    ) {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(includes);
        ArgumentNullException.ThrowIfNull(excludes);
        ArgumentException.ThrowIfNullOrEmpty(query.Text);

        // The user's own ripgrep settings would change the search. With --crlf, "$" is before a "\r\n" too, and "."
        // isn't its "\r".
        List<string> arguments = ["--no-config", "--json", "--crlf", "--hidden"];
        if (!query.IsRegularExpression) {
            arguments.Add("--fixed-strings");
        }

        arguments.Add(query.MatchCase ? "--case-sensitive" : "--ignore-case");
        if (query.WholeWord) {
            arguments.Add("--word-regexp");
        }

        foreach (var glob in includes.NameGlobs) {
            arguments.AddRange(["--type-add", $"{IncludedType}:{glob}"]);
        }

        if (includes.NameGlobs.Count > 0) {
            arguments.AddRange(["--type", IncludedType]);
        }

        // As the explorer hides them: without letter case where the file system has none.
        var option = ignoreCase ? "--iglob" : "--glob";
        foreach (var pattern in excludes.Concat(query.Exclude).Where(pattern => !String.IsNullOrWhiteSpace(pattern))) {
            arguments.AddRange([option, "!" + pattern.Trim()]);
        }

        // With no folder named, ripgrep could read its standard input instead. "--" ends the options: a query may
        // start with "-".
        arguments.AddRange([option, "!.git", "--", query.Text, "."]);
        return arguments;
    }
}
