using System.Text.RegularExpressions;

namespace Oire.Stilion.Search;

/// <summary>
/// What is typed in Quick Open: a file's name, or part of it, and perhaps the line and the column to open it at, as the
/// command line takes them (<see cref="StartupOptions.ResolvePath"/>).
/// </summary>
/// <param name="Name">What the file is found by; empty for the current file, or while nothing is typed.</param>
/// <param name="Line">The line, counted from 1 as the file counts its lines; null for none.</param>
/// <param name="Column">The column, counted from 1; null for none.</param>
internal sealed partial record QuickOpenQuery(string Name, int? Line, int? Column) {
    /// <summary>Whether a line of the current file is asked for: <c>:12</c>, with no name before it.</summary>
    public bool IsLineAlone => Name.Length == 0 && Line is not null;

    /// <summary>
    /// Reads <paramref name="text"/>: only <c>:12</c> or <c>:12:5</c> at its end is a place, so any other colon, such as
    /// a drive letter's, stays in the name. A colon with nothing after it yet is left out: the user is still typing.
    /// </summary>
    public static QuickOpenQuery Parse(string text) {
        ArgumentNullException.ThrowIfNull(text);

        var match = Place().Match(text.Trim());
        return new QuickOpenQuery(
            match.Groups["name"].Value.TrimEnd(),
            NumberOf(match.Groups["line"]),
            NumberOf(match.Groups["column"])
        );
    }

    private static int? NumberOf(Group digits) => digits.Success ? StartupOptions.NumberOf(digits.Value) : null;

    /// <summary>The name, as short as it can be, then the line and the column, if they're there, then a colon typed so far.</summary>
    [GeneratedRegex(
        "^(?<name>.*?)(?::(?<line>[0-9]+)(?::(?<column>[0-9]+))?)?:?$",
        RegexOptions.CultureInvariant | RegexOptions.Singleline
    )]
    private static partial Regex Place();
}
