using System.Diagnostics;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Engine.Utils.Constants;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Coloring;

/// <summary>
/// Tokenizes a document line by line with a TextMate grammar and keeps, for each line, its start in
/// the document, the tokenizer state at its end and its colors. After an edit it re-tokenizes from
/// the changed line only until the state settles: once a line after the change ends in the state
/// it ended in before, every line after it is tokenized as it was.
/// </summary>
/// <remarks>
/// <para>
/// Lines are separated by <see cref="ControlText.LineBreak"/> alone. A text of
/// <c>n</c> line breaks has <c>n + 1</c> lines; an empty text has one empty line. A line's runs
/// cover all of it but its line break; neighbors of the same color are merged, and blanks between
/// tokens join the run before them.
/// </para>
/// <para>
/// A document can be tokenized in steps: <see cref="LoadLines"/> finds the lines without
/// tokenizing any, <see cref="GetRuns"/> tokenizes as far as the lines it's asked for, and
/// <see cref="TokenizeFor"/> goes on from there for a while. The lines tokenized are always the
/// first <see cref="TokenizedLineCount"/>, since each line starts in the state the one before it
/// ended in.
/// </para>
/// </remarks>
internal sealed class LineTokenizer {

    /// <summary>
    /// How long one line may take to tokenize. TextMateSharp stops a line that takes longer and
    /// carries on with the next, so a pathological line can't hang the editor.
    /// </summary>
    private static readonly TimeSpan LineTimeLimit = TimeSpan.FromMilliseconds(500);

    private readonly IGrammar grammar;
    private readonly ThemeColors colors;
    private readonly List<TokenizedLine> lines = [];
    private readonly List<ColorRun> runBuffer = [];
    private string text = String.Empty;

    /// <summary>Tokenizes with <paramref name="grammar"/> and colors with <paramref name="colors"/>.</summary>
    /// <param name="grammar">The grammar, from <see cref="GrammarCatalog.FindGrammar"/>.</param>
    /// <param name="colors">The theme, from <see cref="GrammarCatalog.LoadTheme"/>.</param>
    public LineTokenizer(IGrammar grammar, ThemeColors colors) {
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(colors);

        this.grammar = grammar;
        this.colors = colors;
        lines.Add(new TokenizedLine());
    }

    /// <summary>How many lines the document has.</summary>
    public int LineCount => lines.Count;

    /// <summary>How many lines, from the first, are tokenized; the rest are tokenized when asked for.</summary>
    public int TokenizedLineCount { get; private set; }

    /// <summary>Whether every line is tokenized.</summary>
    public bool IsFullyTokenized => TokenizedLineCount == lines.Count;

    /// <summary>Tokenizes the whole of <paramref name="text"/>, replacing whatever was there.</summary>
    /// <param name="text">The document.</param>
    public void Load(string text) {
        LoadLines(text);
        TokenizeThrough(lines.Count - 1);
    }

    /// <summary>
    /// Takes <paramref name="text"/> in place of whatever was there and finds its lines, without
    /// tokenizing any: <see cref="GetRuns"/> and <see cref="TokenizeFor"/> do that.
    /// </summary>
    /// <param name="text">The document.</param>
    public void LoadLines(string text) {
        ArgumentNullException.ThrowIfNull(text);

        this.text = text;
        lines.Clear();
        lines.Add(new TokenizedLine { Start = 0 });
        var position = text.IndexOf(ControlText.LineBreak);
        while (position >= 0) {
            lines.Add(new TokenizedLine { Start = position + 1 });
            position = text.IndexOf(ControlText.LineBreak, position + 1);
        }

        TokenizedLineCount = 0;
    }

    /// <summary>
    /// Tokenizes the next lines not yet tokenized, for about <paramref name="budget"/>: at least one
    /// line, and no more once the time is up.
    /// </summary>
    /// <param name="budget">How long to go on.</param>
    /// <returns>Whether every line is tokenized now.</returns>
    public bool TokenizeFor(TimeSpan budget) {
        var started = Stopwatch.GetTimestamp();
        while (!IsFullyTokenized) {
            TokenizeThrough(TokenizedLineCount);
            if (Stopwatch.GetElapsedTime(started) >= budget) {
                break;
            }
        }

        return IsFullyTokenized;
    }

    /// <summary>
    /// Applies one edit: replaces the line entries the change removed with the ones it inserted,
    /// shifts the lines after it, and re-tokenizes from <see cref="TextChange.FirstLine"/> until a
    /// line after the change ends in the state it ended in before.
    /// </summary>
    /// <param name="change">The edit, from <see cref="TextChangeTracker.Update"/>.</param>
    /// <param name="newText">The whole document after the edit.</param>
    /// <returns>
    /// The lines that were re-tokenized, whose colors may differ from the ones shown: at least the
    /// lines the change touched, and as many after them as the state took to settle.
    /// </returns>
    public LineRange Apply(TextChange change, string newText) {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(newText);
        ArgumentOutOfRangeException.ThrowIfNegative(change.FirstLine, nameof(change));
        if (change.FirstLine + change.RemovedLineCount >= lines.Count) {
            throw new ArgumentOutOfRangeException(
                nameof(change),
                $"The change ends on line {change.FirstLine + change.RemovedLineCount}, "
                    + $"but the document has {lines.Count} lines."
            );
        }

        text = newText;
        var first = change.FirstLine;
        var firstStart = lines[first].Start;

        // Whether the lines the change touched were all tokenized: if not, the change reaches into
        // the lines not tokenized yet, and the tokenized ones now end where it starts.
        var reachesUntokenized = first + change.RemovedLineCount >= TokenizedLineCount;

        // The entry of the line the removed text ends on stays: it holds the state that line ended
        // in, which the last line of the inserted text is compared with. The entries before it
        // go, and one new entry for each inserted line break goes in before it.
        lines.RemoveRange(first, change.RemovedLineCount);
        lines.InsertRange(first, Enumerable.Range(0, change.InsertedLineCount).Select(_ => new TokenizedLine()));
        var lastChanged = first + change.InsertedLineCount;

        // The changed lines: the first starts where it did, and each of the others after a line
        // break of the inserted text.
        lines[first].Start = firstStart;
        var breakAt = change.InsertedText.IndexOf(ControlText.LineBreak);
        for (var line = first + 1; line <= lastChanged; line++) {
            lines[line].Start = change.Start + breakAt + 1;
            breakAt = change.InsertedText.IndexOf(ControlText.LineBreak, breakAt + 1);
        }

        var shift = change.InsertedText.Length - change.RemovedLength;
        for (var line = lastChanged + 1; line < lines.Count; line++) {
            lines[line].Start += shift;
        }

        if (reachesUntokenized) {
            // Tokenized when they're asked for, from the line before the change.
            TokenizedLineCount = Math.Min(TokenizedLineCount, first);
            return new LineRange(first, lastChanged);
        }

        TokenizedLineCount += change.InsertedLineCount - change.RemovedLineCount;
        var state = first == 0 ? null : lines[first - 1].EndState;
        var current = first;
        while (true) {
            var storedEndState = lines[current].EndState;
            state = Tokenize(current, state);
            if (current == lines.Count - 1
                || (current >= lastChanged && Equals(state, storedEndState))
                || current + 1 == TokenizedLineCount) {
                // The state settled, or the next line isn't tokenized yet and will start from this one.
                return new LineRange(first, current);
            }

            current++;
        }
    }

    /// <summary>
    /// The colors of the lines from <paramref name="firstLine"/> to <paramref name="lastLine"/>,
    /// both included, tokenizing first whatever lines up to <paramref name="lastLine"/> aren't yet.
    /// </summary>
    /// <param name="firstLine">The first line, counted from 0.</param>
    /// <param name="lastLine">The last line; not before <paramref name="firstLine"/>.</param>
    /// <returns>The runs, in order, with their starts as positions in the document.</returns>
    public IReadOnlyList<ColorRun> GetRuns(int firstLine, int lastLine) {
        ArgumentOutOfRangeException.ThrowIfNegative(firstLine);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lastLine, lines.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(lastLine, firstLine);

        TokenizeThrough(lastLine);
        List<ColorRun> result = [];
        for (var line = firstLine; line <= lastLine; line++) {
            var start = lines[line].Start;
            foreach (var run in lines[line].Runs) {
                result.Add(run with { Start = start + run.Start });
            }
        }

        return result;
    }

    /// <summary>
    /// The colors of <paramref name="line"/>, relative to its start, tokenizing first whatever
    /// lines up to it aren't yet.
    /// </summary>
    /// <param name="line">The line, counted from 0.</param>
    public IReadOnlyList<ColorRun> GetLineRuns(int line) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, lines.Count);

        TokenizeThrough(line);
        return lines[line].Runs;
    }

    /// <summary>Where <paramref name="line"/> starts in the document.</summary>
    /// <param name="line">The line, counted from 0.</param>
    public int GetLineStart(int line) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, lines.Count);

        return lines[line].Start;
    }

    /// <summary>How long <paramref name="line"/> is, without its line break.</summary>
    /// <param name="line">The line, counted from 0.</param>
    public int GetLineLength(int line) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, lines.Count);

        return GetLineEnd(line) - lines[line].Start;
    }

    /// <summary>Where <paramref name="line"/> ends in the document, before its line break.</summary>
    private int GetLineEnd(int line) => line + 1 < lines.Count ? lines[line + 1].Start - 1 : text.Length;

    /// <summary>Tokenizes the lines not yet tokenized up to <paramref name="lastLine"/>.</summary>
    private void TokenizeThrough(int lastLine) {
        var state = TokenizedLineCount == 0 ? null : lines[TokenizedLineCount - 1].EndState;
        while (TokenizedLineCount <= lastLine) {
            state = Tokenize(TokenizedLineCount, state);
            TokenizedLineCount++;
        }
    }

    /// <summary>
    /// Tokenizes <paramref name="line"/> from <paramref name="startState"/> and stores its runs and
    /// end state.
    /// </summary>
    /// <returns>The state at the end of the line.</returns>
    private IStateStack Tokenize(int line, IStateStack? startState) {
        var entry = lines[line];
        var length = GetLineEnd(line) - entry.Start;
        var result = grammar.TokenizeLine(text.AsMemory(entry.Start, length), startState, LineTimeLimit);

        var lineText = text.AsSpan(entry.Start, length);
        runBuffer.Clear();
        var covered = 0;
        foreach (var token in result.Tokens) {
            // The grammar sees the line with a line break at its end; tokens may reach past it.
            var tokenEnd = Math.Min(token.EndIndex, length);
            if (tokenEnd <= covered) {
                continue;
            }

            // Blanks between tokens take the color of the run before them, whatever their scopes
            // say: the color of a blank can't be seen, and "public static" stays one run.
            var color = runBuffer.Count > 0 && lineText[covered..tokenEnd].IndexOfAnyExcept(' ', '\t') < 0
                ? runBuffer[^1].Color
                : colors.GetColor(token.Scopes);
            AddRun(covered, tokenEnd - covered, color);
            covered = tokenEnd;
        }

        // A line stopped at the time limit has no tokens for its rest; it gets the default color.
        if (covered < length) {
            AddRun(covered, length - covered, colors.DefaultForeground);
        }

        entry.Runs = [.. runBuffer];
        entry.EndState = result.RuleStack;

        return result.RuleStack;
    }

    /// <summary>
    /// Adds a run to <see cref="runBuffer"/>, merging it with the one before when it has the same
    /// color.
    /// </summary>
    private void AddRun(int start, int length, int color) {
        if (runBuffer.Count > 0 && runBuffer[^1].Color == color) {
            var last = runBuffer[^1];
            runBuffer[^1] = last with { Length = last.Length + length };
        } else {
            runBuffer.Add(new ColorRun(start, length, color));
        }
    }
}
