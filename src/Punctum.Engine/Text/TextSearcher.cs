using System.Text;
using System.Text.RegularExpressions;

namespace Oire.Punctum.Engine.Text;

/// <summary>
/// Finds a query in a text, the next or the previous match from the selection, going on from the
/// other end of the text when it reaches one, and replaces one match or every match. Plain .NET, so
/// the Agent and Phase 2 can share it.
/// </summary>
/// <remarks>
/// <para>
/// Every query becomes a .NET regular expression (<see cref="Regex"/>): text to find as it is is
/// escaped. <see cref="RegexOptions.Multiline"/> makes <c>^</c> and <c>$</c> match at each line's
/// start and end, <see cref="RegexOptions.CultureInvariant"/> cases letters the same in every
/// culture, and, unless Match case is on, <see cref="RegexOptions.IgnoreCase"/>. The text's line
/// breaks are <c>\n</c>.
/// </para>
/// <para>
/// A pattern runs on <see cref="RegexOptions.NonBacktracking"/>, which takes time in proportion to the
/// text whatever the pattern, unless it uses what that engine lacks (backreferences, lookarounds,
/// atomic groups, conditionals): then it runs on the backtracking interpreter. Both are safe under
/// Native AOT, since neither emits code; <see cref="RegexOptions.Compiled"/> isn't used. Either way a
/// search stops after <see cref="MatchTimeout"/>, so a pattern that backtracks without end can't hang
/// the GUI thread, and returns <see cref="TextSearchErrorKind.TimedOut"/>.
/// </para>
/// <para>
/// Nothing here throws for what the user typed: a pattern that doesn't parse, an empty query and a
/// timeout come back as a <see cref="TextSearchError"/>. Matches never overlap the selection they're
/// found from: the next match starts at or after its end, the previous one ends at or before its
/// start.
/// </para>
/// </remarks>
public sealed class TextSearcher {
    /// <summary>How long one search may take before it is stopped.</summary>
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private readonly Regex? regex;

    /// <summary>Makes a searcher for <paramref name="query"/>, matched as <paramref name="options"/> say.</summary>
    public TextSearcher(string query, TextSearchOptions options) : this(query, options, MatchTimeout) { }

    /// <summary>
    /// Makes a searcher for <paramref name="query"/> whose searches stop after
    /// <paramref name="matchTimeout"/>, so tests needn't wait a second for a timeout.
    /// </summary>
    internal TextSearcher(string query, TextSearchOptions options, TimeSpan matchTimeout) {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(options);

        Query = query;
        Options = options;
        if (query.Length == 0) {
            Error = TextSearchError.EmptyQuery;
            return;
        }

        var regexOptions = RegexOptions.Multiline | RegexOptions.CultureInvariant;
        if (!options.MatchCase) {
            regexOptions |= RegexOptions.IgnoreCase;
        }

        string pattern;
        if (options.IsRegularExpression) {
            // Parsed alone first, so a problem's position is where the user typed it, not in the wrapping.
            try {
                _ = new Regex(query, regexOptions, matchTimeout);
            } catch (RegexParseException exception) {
                Error = TextSearchError.BadPattern(exception);
                return;
            }

            pattern = options.WholeWord ? $@"\b(?:{query})\b" : query;
        } else {
            pattern = Regex.Escape(query);
            if (options.WholeWord) {
                // A boundary only where the query's own end is a word character: "(x" as a whole word
                // is found after a letter too, as VS Code finds it.
                pattern = (IsWordCharacter(query[0]) ? @"\b" : String.Empty)
                    + pattern
                    + (IsWordCharacter(query[^1]) ? @"\b" : String.Empty);
            }
        }

        try {
            regex = new Regex(pattern, regexOptions | RegexOptions.NonBacktracking, matchTimeout);
            UsesNonBacktracking = true;
        } catch (NotSupportedException) {
            // Backreferences, lookarounds, atomic groups and conditionals need backtracking.
            regex = new Regex(pattern, regexOptions, matchTimeout);
        } catch (RegexParseException exception) {
            Error = TextSearchError.BadPattern(exception);
        }
    }

    /// <summary>What is searched for.</summary>
    public string Query { get; }

    /// <summary>How it's matched.</summary>
    public TextSearchOptions Options { get; }

    /// <summary>Why the query can't be searched for, an empty one or a pattern that doesn't parse; null when it can.</summary>
    public TextSearchError? Error { get; }

    /// <summary>Whether the pattern runs on <see cref="RegexOptions.NonBacktracking"/>, for tests.</summary>
    internal bool UsesNonBacktracking { get; }

    /// <summary>
    /// Finds the first match that starts at or after the selection's end, or, when there's none after
    /// it, the first match in the text (<see cref="TextSearchResult.IsWrapped"/>). An empty match where
    /// the selection is, empty too, is passed over, so finding again moves on.
    /// </summary>
    /// <param name="text">The text, its line breaks <c>\n</c>.</param>
    /// <param name="selectionStart">Where the selection starts.</param>
    /// <param name="selectionLength">How long it is; 0 for the caret alone.</param>
    public TextSearchResult FindNext(string text, int selectionStart, int selectionLength) {
        ArgumentNullException.ThrowIfNull(text);
        var (start, end) = Clamp(text, selectionStart, selectionLength);
        if (Error is not null) {
            return new TextSearchResult(null, false, Error);
        }

        try {
            var match = regex!.Match(text, end);
            if (match.Success && match.Length == 0 && match.Index == start && start == end) {
                // The caret is at an empty match already: the next one is further on.
                match = end < text.Length ? regex.Match(text, NextPosition(text, end)) : Match.Empty;
            }

            if (match.Success) {
                return new TextSearchResult(new TextSearchMatch(match.Index, match.Length), false, null);
            }

            match = regex.Match(text);
            return match.Success
                ? new TextSearchResult(new TextSearchMatch(match.Index, match.Length), true, null)
                : TextSearchResult.NotFound;
        } catch (RegexMatchTimeoutException exception) {
            return new TextSearchResult(null, false, TextSearchError.TimedOut(exception));
        }
    }

    /// <summary>
    /// Finds the last match that ends at or before the selection's start, or, when there's none before
    /// it, the last match in the text (<see cref="TextSearchResult.IsWrapped"/>). Matches are those a
    /// search from the start of the text finds one after another, which never overlap each other. An
    /// empty match where the selection is, empty too, is passed over.
    /// </summary>
    /// <param name="text">The text, its line breaks <c>\n</c>.</param>
    /// <param name="selectionStart">Where the selection starts.</param>
    /// <param name="selectionLength">How long it is; 0 for the caret alone.</param>
    public TextSearchResult FindPrevious(string text, int selectionStart, int selectionLength) {
        ArgumentNullException.ThrowIfNull(text);
        var (start, end) = Clamp(text, selectionStart, selectionLength);
        if (Error is not null) {
            return new TextSearchResult(null, false, Error);
        }

        try {
            TextSearchMatch? before = null;
            TextSearchMatch? last = null;
            for (var match = regex!.Match(text); match.Success; match = match.NextMatch()) {
                last = new TextSearchMatch(match.Index, match.Length);
                var isSelection = match.Length == 0 && match.Index == start && start == end;
                if (match.Index + match.Length <= start && !isSelection) {
                    before = last;
                }
            }

            if (before is not null) {
                return new TextSearchResult(before, false, null);
            }

            return last is null ? TextSearchResult.NotFound : new TextSearchResult(last, true, null);
        } catch (RegexMatchTimeoutException exception) {
            return new TextSearchResult(null, false, TextSearchError.TimedOut(exception));
        }
    }

    /// <summary>
    /// When the selection is exactly a match, makes the edit that replaces it with
    /// <paramref name="replacement"/>; otherwise <paramref name="edit"/> is null and nothing's to
    /// replace. In a regular expression's replacement, <c>$1</c> and <c>${name}</c> are its groups and
    /// <c>$$</c> a dollar sign; plain text is put in as it is.
    /// </summary>
    /// <param name="text">The text, its line breaks <c>\n</c>.</param>
    /// <param name="selectionStart">Where the selection starts.</param>
    /// <param name="selectionLength">How long it is.</param>
    /// <param name="replacement">What replaces the match.</param>
    /// <param name="edit">The edit, or null when the selection isn't a match.</param>
    /// <returns>Why the search failed; null when it ran.</returns>
    public TextSearchError? TryReplace(
        string text,
        int selectionStart,
        int selectionLength,
        string replacement,
        out TextReplacement? edit
    ) {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(replacement);
        edit = null;
        var (start, end) = Clamp(text, selectionStart, selectionLength);
        if (Error is not null) {
            return Error;
        }

        try {
            var match = regex!.Match(text, start);
            if (match.Success && match.Index == start && match.Length == end - start) {
                edit = new TextReplacement(start, match.Length, Expand(match, replacement));
            }

            return null;
        } catch (RegexMatchTimeoutException exception) {
            return TextSearchError.TimedOut(exception);
        }
    }

    /// <summary>
    /// Replaces every match with <paramref name="replacement"/>, as <see cref="TryReplace"/> replaces
    /// one, and says how many and with what edit. The matches are those a search from the start finds
    /// one after another.
    /// </summary>
    /// <param name="text">The text, its line breaks <c>\n</c>.</param>
    /// <param name="replacement">What replaces each match.</param>
    public ReplacedText ReplaceAll(string text, string replacement) {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(replacement);
        if (Error is not null) {
            return ReplacedText.Failed(Error);
        }

        List<int> oldStarts = [];
        List<int> oldEnds = [];
        List<int> newStarts = [];
        List<int> newLengths = [];
        StringBuilder replaced = new();
        try {
            var first = -1;
            var lastEnd = 0;
            for (var match = regex!.Match(text); match.Success; match = match.NextMatch()) {
                if (first < 0) {
                    first = match.Index;
                } else {
                    replaced.Append(text, lastEnd, match.Index - lastEnd);
                }

                var expanded = Expand(match, replacement);
                oldStarts.Add(match.Index);
                oldEnds.Add(match.Index + match.Length);
                newStarts.Add(first + replaced.Length);
                newLengths.Add(expanded.Length);
                replaced.Append(expanded);
                lastEnd = match.Index + match.Length;
            }

            TextReplacement? edit = first < 0 ? null : new TextReplacement(first, lastEnd - first, replaced.ToString());
            return new ReplacedText(edit, [.. oldStarts], [.. oldEnds], [.. newStarts], [.. newLengths], null);
        } catch (RegexMatchTimeoutException exception) {
            return ReplacedText.Failed(TextSearchError.TimedOut(exception));
        }
    }

    /// <summary>
    /// Whether <paramref name="character"/> is one a word is made of, as <c>\w</c> and <c>\b</c> take
    /// it: a letter, a digit, a combining mark, or a connector such as <c>_</c>.
    /// </summary>
    public static bool IsWordCharacter(char character) =>
        Char.IsLetterOrDigit(character)
        || Char.GetUnicodeCategory(character) is System.Globalization.UnicodeCategory.NonSpacingMark
            or System.Globalization.UnicodeCategory.SpacingCombiningMark
            or System.Globalization.UnicodeCategory.ConnectorPunctuation;

    /// <summary>What replaces <paramref name="match"/>: a regular expression's groups put in, plain text as it is.</summary>
    private string Expand(Match match, string replacement) =>
        Options.IsRegularExpression ? match.Result(replacement) : replacement;

    /// <summary>The selection's start and end, kept within the text.</summary>
    private static (int Start, int End) Clamp(string text, int selectionStart, int selectionLength) {
        var start = Math.Clamp(selectionStart, 0, text.Length);
        var end = Math.Clamp((long)selectionStart + Math.Max(0, selectionLength), start, text.Length);
        return (start, (int)end);
    }

    /// <summary>The position after the character at <paramref name="position"/>, a surrogate pair taken whole.</summary>
    private static int NextPosition(string text, int position) =>
        Char.IsHighSurrogate(text[position]) && position + 1 < text.Length && Char.IsLowSurrogate(text[position + 1])
            ? position + 2
            : position + 1;
}
