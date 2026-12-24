using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Oire.Stilion.Engine.Search.Ripgrep;
using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// Reads what <c>rg --json</c> writes, one JSON object a line, into matches with the lines and columns the editor
/// shows, from ripgrep's byte offsets.
/// </summary>
/// <remarks>
/// <para>
/// ripgrep takes a byte order mark away and turns UTF-16 with one into UTF-8, so its lines start where the editor's do.
/// It gives a long line whole even with <c>--max-columns</c>, so the preview is cut here, and the matches of one line are
/// at most as many as a search gives (<see cref="RipgrepLineReader"/>).
/// </para>
/// <para>
/// Two kinds of file may still have a match elsewhere in the editor, since ripgrep doesn't tell enough. A <c>\r</c>
/// alone is a line break in the editor and not to ripgrep: it's counted on the lines that have a match, but one on an
/// earlier line makes the line numbers after it too low by one. And a file in a legacy encoding is taken for one with
/// a byte a character, which East Asian ones are not.
/// </para>
/// </remarks>
internal static class RipgrepJsonParser {
    /// <summary>The most code units of a line a preview holds, beside its ellipses.</summary>
    public const int PreviewLimit = 250;

    /// <summary>How many code units a preview that starts inside a line shows before the match.</summary>
    public const int PreviewLead = 50;

    /// <summary>
    /// Reads a line that isn't valid UTF-8, and so belongs to a file in a legacy encoding: a character for each byte,
    /// as the editor has with the encodings of one byte a character, the ones outside ASCII unknown.
    /// </summary>
    private static readonly Encoding SingleByte = Encoding.GetEncoding(
        "us-ascii",
        EncoderFallback.ExceptionFallback,
        new DecoderReplacementFallback("\uFFFD")
    );

    /// <summary>
    /// <paramref name="line"/>, of a file in the encoding <paramref name="codePage"/>, as a match has it when ripgrep
    /// gives its bytes, those outside ASCII unknown.
    /// </summary>
    public static string ReadAsLegacy(string line, int codePage) =>
        SingleByte.GetString(CodePageEncodings.Get(codePage).GetBytes(line));

    /// <summary>Reads the matches as ripgrep writes them.</summary>
    /// <param name="output">ripgrep's standard output, which stays open.</param>
    /// <param name="onMalformedLine">
    /// Told why a line was skipped, for the log: it isn't JSON, or not a match as ripgrep writes them.
    /// </param>
    /// <param name="onSummary">
    /// Told of ripgrep's summary, its last message. It writes none when it refuses the search, as for a bad regular
    /// expression, and one when it only couldn't read some files: its exit code is the same for both.
    /// </param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>
    /// The matches of one of ripgrep's messages at a time, so a file comes once for each line of it that has matches.
    /// </returns>
    public static async IAsyncEnumerable<SearchFileResult> ParseAsync(
        Stream output,
        Action<JsonException> onMalformedLine,
        Action? onSummary = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(onMalformedLine);

        RipgrepLineReader reader = new(output, RipgrepSearcher.ResultLimit);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line) {
            SearchFileResult? result = null;
            try {
                result = ParseLine(line.Span, onSummary);
            } catch (JsonException exception) {
                onMalformedLine(exception);
            }

            if (result is not null) {
                yield return result;
            }
        }
    }

    /// <summary>Reads one line of ripgrep's output.</summary>
    /// <returns>
    /// Its matches, their path without the <c>./</c> of a search in the current folder, or null when it's a message of
    /// another type than <c>match</c>.
    /// </returns>
    /// <exception cref="JsonException">The line isn't JSON, or not a match as ripgrep writes them.</exception>
    private static SearchFileResult? ParseLine(ReadOnlySpan<byte> line, Action? onSummary) {
        var message = JsonSerializer.Deserialize(line, RipgrepJsonContext.Default.RipgrepMessage)
            ?? throw new JsonException("A null in place of a message.");
        if (message.Type != RipgrepMessage.MatchType) {
            if (message.Type == RipgrepMessage.SummaryType) {
                onSummary?.Invoke();
            }

            return null;
        }

        var match = message.Data?.Deserialize(RipgrepJsonContext.Default.RipgrepMatch)
            ?? throw new JsonException("A match without its data.");
        var path = RipgrepPathParser.FromRoot(match.Path.Text ?? Encoding.UTF8.GetString(BytesOf(match.Path)));
        var lines = match.Lines.Text ?? SingleByte.GetString(BytesOf(match.Lines));
        RipgrepLineCursor cursor = new(lines, isSingleByte: match.Lines.Text is null);
        var submatches = match.Submatches;
        if (submatches.Count == 0) {
            // ripgrep leaves out the empty match at the end of a file with no line break there, as "$" finds.
            var end = match.Lines.Bytes?.Length ?? Encoding.UTF8.GetByteCount(lines);
            submatches = [new(end, end)];
        }

        List<SearchMatch> matches = new(submatches.Count);
        var last = 0;
        foreach (var (start, end) in submatches) {
            if (start < last || end < start || !cursor.TryMoveTo(start)) {
                throw new JsonException("A match outside its line, or before the one before it.");
            }

            var lineNumber = match.LineNumber + cursor.LineBreaks;
            var column = cursor.Column + 1;
            var position = cursor.Position;
            var index = cursor.Index;
            var lineStart = cursor.LineStart;
            if (!cursor.TryMoveTo(end)) {
                throw new JsonException("A match that ends after its line.");
            }

            var length = cursor.Position - position;
            var preview = CutPreview(lines, lineStart, index, length, out var isWhole);
            matches.Add(new(path, lineNumber, column, length, preview) {
                IsPreviewExact = isWhole && match.Lines.Text is not null,
            });
            last = end;
        }

        return new(path, matches);
    }

    private static byte[] BytesOf(RipgrepText text) =>
        text.Bytes ?? throw new JsonException("Neither a text nor its bytes.");

    /// <summary>
    /// The line from <paramref name="lineStart"/> without its line break, or, when it's longer than
    /// <see cref="PreviewLimit"/>, as much of it from its start, or else from a little before the match, with an
    /// ellipsis at each end that was cut. It never looks further than that: a minified file is one line of megabytes,
    /// with thousands of matches.
    /// </summary>
    /// <param name="text">What ripgrep gave, which may be several lines.</param>
    /// <param name="lineStart">Where the line starts in it.</param>
    /// <param name="matchStart">Where the match does.</param>
    /// <param name="matchLength">How long the match is.</param>
    /// <param name="isWhole">Whether nothing was cut.</param>
    private static string CutPreview(string text, int lineStart, int matchStart, int matchLength, out bool isWhole) {
        var showsFromStart =
            matchStart - lineStart + Math.Min(matchLength, PreviewLimit - PreviewLead) <= PreviewLimit;
        var start = showsFromStart ? lineStart : matchStart - PreviewLead;

        // One more than the limit, where the line break of a line that just fits is.
        var window = text.AsSpan(start, Math.Min(text.Length - start, PreviewLimit + 1));
        var lineBreak = window.IndexOfAny('\r', '\n');
        var isCut = lineBreak < 0 && window.Length > PreviewLimit;
        var end = start + (lineBreak >= 0 ? lineBreak : Math.Min(window.Length, PreviewLimit));

        // Never half of a surrogate pair.
        if (!showsFromStart && Char.IsLowSurrogate(text[start])) {
            start++;
        }

        if (isCut && Char.IsLowSurrogate(text[end])) {
            end--;
        }

        isWhole = showsFromStart && !isCut;
        return String.Concat(
            showsFromStart ? String.Empty : SearchMatch.Ellipsis,
            text.AsSpan(start, end - start),
            isCut ? SearchMatch.Ellipsis : String.Empty
        );
    }
}
