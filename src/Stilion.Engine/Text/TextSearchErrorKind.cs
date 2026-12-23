namespace Oire.Stilion.Engine.Text;

/// <summary>Why a <see cref="TextSearcher"/> couldn't search.</summary>
public enum TextSearchErrorKind {
    /// <summary>The query is empty: there's nothing to find.</summary>
    EmptyQuery,

    /// <summary>The query is a regular expression .NET can't parse.</summary>
    BadPattern,

    /// <summary>
    /// The regular expression took longer than <see cref="TextSearcher.MatchTimeout"/> on the text,
    /// such as a pattern that backtracks without end, and was stopped.
    /// </summary>
    TimedOut,
}
