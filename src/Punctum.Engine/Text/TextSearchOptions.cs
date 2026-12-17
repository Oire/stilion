namespace Oire.Punctum.Engine.Text;

/// <summary>How a <see cref="TextSearcher"/> matches its query: every option off by default.</summary>
public sealed record TextSearchOptions {
    /// <summary>Whether upper and lower case must match; off, they're the same, as the invariant culture cases them.</summary>
    public bool MatchCase { get; init; }

    /// <summary>
    /// Whether a match must be a whole word: no word character just before or after it where the
    /// query's own end is one. A regular expression is wrapped in <c>\b(?:…)\b</c>.
    /// </summary>
    public bool WholeWord { get; init; }

    /// <summary>Whether the query is a .NET regular expression rather than text to find as it is.</summary>
    public bool IsRegularExpression { get; init; }
}
