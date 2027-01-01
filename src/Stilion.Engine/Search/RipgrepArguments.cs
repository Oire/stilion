using Oire.Stilion.Engine.Utils.Constants;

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
    /// <param name="excludes">The patterns of the files the settings leave out (<see cref="SearchExcludes.Globs"/>).</param>
    /// <param name="ignoreCase">Whether the files' names are the same in upper and lower case, as on Windows.</param>
    /// <param name="isInRepository">Whether the folder is in a Git repository.</param>
    public static IReadOnlyList<string> ForSearch(
        SearchQuery query,
        SearchIncludes includes,
        IReadOnlyList<string> excludes,
        bool ignoreCase,
        bool isInRepository
    ) {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(includes);
        ArgumentNullException.ThrowIfNull(excludes);
        ArgumentException.ThrowIfNullOrEmpty(query.Text);

        // With --crlf, "$" is before a "\r\n" too, and "." isn't its "\r".
        List<string> arguments = [
            "--json",
            "--crlf",
            // What the editor doesn't open: one line of such a file could take all of the memory.
            "--max-filesize",
            $"{FileLimit.MaximumMegabytes}M",
            .. ForScope([.. excludes, .. query.Exclude], ignoreCase, isInRepository),
        ];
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

        // With no folder named, ripgrep could read its standard input instead. "--" ends the options: a query may
        // start with "-".
        arguments.AddRange(["--", query.Text, "."]);
        return arguments;
    }

    /// <summary>
    /// The arguments that list the files a search in the current folder looks into, for <see cref="RipgrepPathParser"/>.
    /// </summary>
    /// <param name="excludes">The patterns of the files the settings leave out (<see cref="SearchExcludes.Globs"/>).</param>
    /// <param name="ignoreCase">Whether the files' names are the same in upper and lower case, as on Windows.</param>
    /// <param name="isInRepository">Whether the folder is in a Git repository.</param>
    public static IReadOnlyList<string> ForFiles(IReadOnlyList<string> excludes, bool ignoreCase, bool isInRepository) {
        ArgumentNullException.ThrowIfNull(excludes);

        // A name may have a line break in it on Linux, never a null character.
        return ["--files", "--null", .. ForScope(excludes, ignoreCase, isInRepository), "."];
    }

    /// <summary>
    /// Whether <paramref name="reason"/>, why ripgrep refused its arguments, is that it can't read
    /// <paramref name="pattern"/>, one of the excludes.
    /// </summary>
    public static bool IsRefusedExclude(string pattern, string reason) {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(reason);

        return reason.StartsWith($"error parsing glob '{ExcludeGlob(pattern)}': ", StringComparison.Ordinal);
    }

    /// <summary>Which files ripgrep takes, the same ones for a search and for a list.</summary>
    private static List<string> ForScope(IReadOnlyList<string> excludes, bool ignoreCase, bool isInRepository) {
        // The user's own ripgrep settings would change the files.
        List<string> arguments = ["--no-config", "--hidden"];
        if (!isInRepository) {
            // .gitignore counts there too, as in the explorer: those of the folder and of the ones in it. ripgrep would also
            // take those of every folder above, up to the drive's, and git's own for the user. Not for a folder in a
            // repository, where the first option would have it go on above the top.
            arguments.AddRange(["--no-require-git", "--no-ignore-parent", "--no-ignore-global"]);
        }

        // As the explorer hides them: without letter case where the file system has none.
        var option = ignoreCase ? "--iglob" : "--glob";
        foreach (var pattern in excludes.Where(pattern => !String.IsNullOrWhiteSpace(pattern))) {
            arguments.AddRange([option, ExcludeGlob(pattern)]);
        }

        arguments.AddRange([option, "!.git"]);
        return arguments;
    }

    private static string ExcludeGlob(string pattern) => "!" + pattern.Trim();
}
