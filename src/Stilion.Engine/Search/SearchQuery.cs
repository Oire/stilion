namespace Oire.Stilion.Engine.Search;

/// <summary>What to search a project's files for, and in which of them: every option off by default.</summary>
/// <param name="Text">The text to find, or the regular expression.</param>
public sealed record SearchQuery(string Text) {
    /// <summary>Whether upper and lower case must match.</summary>
    public bool MatchCase { get; init; }

    /// <summary>Whether a match must be a whole word.</summary>
    public bool WholeWord { get; init; }

    /// <summary>
    /// Whether <see cref="Text"/> is a regular expression, in ripgrep's syntax, rather than text to find as it is.
    /// </summary>
    public bool IsRegularExpression { get; init; }

    /// <summary>
    /// The patterns of the only files to search, as <c>*.cs</c> or <c>src/**</c>; empty for every file. A pattern that
    /// starts with <c>!</c> leaves its files out.
    /// </summary>
    public IReadOnlyList<string> Include { get; init; } = [];

    /// <summary>The patterns of the files not to search, beside the ones the settings exclude.</summary>
    public IReadOnlyList<string> Exclude { get; init; } = [];
}
