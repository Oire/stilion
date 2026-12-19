using System.Text.RegularExpressions;

namespace Oire.Punctum.Engine.Text;

/// <summary>
/// Why a <see cref="TextSearcher"/> couldn't search, for the app to say in its own words: the Engine
/// has no translations.
/// </summary>
/// <param name="Kind">What went wrong.</param>
/// <param name="ParseError">For a bad pattern, what .NET found wrong with it; <see cref="RegexParseError.Unknown"/> otherwise.</param>
/// <param name="Position">For a bad pattern, where in the pattern .NET found it, from 0; -1 otherwise.</param>
/// <param name="Detail">.NET's own message, in English, which quotes the pattern; empty when there's none.</param>
public sealed record TextSearchError(TextSearchErrorKind Kind, RegexParseError ParseError, int Position, string Detail) {
    /// <summary>The query is empty.</summary>
    public static TextSearchError EmptyQuery { get; } = new(TextSearchErrorKind.EmptyQuery, RegexParseError.Unknown, -1, String.Empty);

    /// <summary>The search ran out of time.</summary>
    internal static TextSearchError TimedOut(RegexMatchTimeoutException exception) =>
        new(TextSearchErrorKind.TimedOut, RegexParseError.Unknown, -1, exception.Message);

    /// <summary>The pattern doesn't parse.</summary>
    internal static TextSearchError BadPattern(RegexParseException exception) =>
        new(TextSearchErrorKind.BadPattern, exception.Error, exception.Offset, exception.Message);
}
