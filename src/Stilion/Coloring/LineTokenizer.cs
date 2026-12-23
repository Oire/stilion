using System.Diagnostics;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Utils.Constants;
using TextMateSharp.Grammars;

namespace Oire.Stilion.Coloring;

/// <summary>
/// Tokenizes a document line by line with a TextMate grammar and keeps, for each line, its start in
/// the document, the tokenizer states at its start and its end, and its colors. After an edit it
/// tokenizes again from the changed line only until the state settles: once a line after the change
/// ends in the state it ended in before, every line after it is tokenized as it was.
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
/// <see cref="TokenizeFor"/> goes on from there for a while. An edit, too, tokenizes at once only as
/// far as it's told (<see cref="Apply"/>, the last line in view), and the lines after it whose
/// state it changed are tokenized again in steps or when asked for; until then they keep the runs
/// they had (<c>docs/spikes/coloring.md</c>, "Typing /* and the option for Phase 1"). The lines
/// whose runs are up to date are always the first <see cref="TokenizedLineCount"/>, since each line
/// starts in the state the one before it ended in. A line past them that was tokenized from the state
/// the line before it ends in now, with its text as it is now, is up to date as soon as the lines
/// before it are, so tokenizing again stops where the state settles, and goes on where the next edit
/// was.
/// </para>
/// </remarks>
internal sealed class LineTokenizer {

    /// <summary>
    /// How long one line may take to tokenize. TextMateSharp stops a line that takes longer and
    /// carries on with the next, so a pathological line can't hang the editor.
    /// </summary>
    /// <remarks>
    /// The limit is wall-clock time, and a grammar compiles its patterns the first time a line
    /// reaches them, inside the limit: the first line of a C++ or PHP file took 40 to 80 ms on an
    /// idle machine, and 1 ms once compiled. On a busy machine such a line can run out of time, and
    /// its colors and the state after it then differ from what the same text gives another time.
    /// </remarks>
    internal static readonly TimeSpan DefaultLineTimeLimit = TimeSpan.FromMilliseconds(500);

    private readonly IGrammar grammar;
    private readonly ThemeColors colors;
    private readonly TimeSpan lineTimeLimit;
    private readonly List<TokenizedLine> lines = [];
    private readonly List<ColorRun> runBuffer = [];
    private readonly List<LineRange> tokenizedLines = [];
    private string text = String.Empty;

    /// <summary>
    /// Tokenizes with <paramref name="grammar"/> and colors with <paramref name="colors"/>, each line
    /// for up to <see cref="DefaultLineTimeLimit"/>.
    /// </summary>
    /// <param name="grammar">The grammar, from <see cref="GrammarCatalog.FindGrammar"/>.</param>
    /// <param name="colors">The theme, from <see cref="GrammarCatalog.LoadTheme"/>.</param>
    public LineTokenizer(IGrammar grammar, ThemeColors colors) : this(grammar, colors, DefaultLineTimeLimit) {
    }

    /// <summary>
    /// Tokenizes with <paramref name="grammar"/> and colors with <paramref name="colors"/>, each line
    /// for up to <paramref name="lineTimeLimit"/>.
    /// </summary>
    /// <param name="grammar">The grammar, from <see cref="GrammarCatalog.FindGrammar"/>.</param>
    /// <param name="colors">The theme, from <see cref="GrammarCatalog.LoadTheme"/>.</param>
    /// <param name="lineTimeLimit">
    /// How long one line may take; <see cref="TimeSpan.MaxValue"/> for no limit, so that what the
    /// tokenizer gives depends on the text alone, not on how busy the machine is.
    /// </param>
    public LineTokenizer(IGrammar grammar, ThemeColors colors, TimeSpan lineTimeLimit) {
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(colors);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lineTimeLimit, TimeSpan.Zero);

        this.grammar = grammar;
        this.colors = colors;
        this.lineTimeLimit = lineTimeLimit;
        lines.Add(new TokenizedLine());
    }

    /// <summary>How many lines the document has.</summary>
    public int LineCount => lines.Count;

    /// <summary>
    /// How many lines, from the first, are tokenized with their runs up to date; the rest are
    /// tokenized, or tokenized again, in steps or when asked for.
    /// </summary>
    public int TokenizedLineCount { get; private set; }

    /// <summary>Whether every line is tokenized, its runs up to date.</summary>
    public bool IsFullyTokenized => TokenizedLineCount == lines.Count;

    /// <summary>
    /// Whether <paramref name="line"/> is tokenized, its runs up to date, so
    /// <see cref="GetLineRuns"/> gives them without tokenizing anything.
    /// </summary>
    /// <param name="line">The line, counted from 0.</param>
    public bool IsTokenized(int line) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, lines.Count);

        return line < TokenizedLineCount;
    }

    /// <summary>
    /// The lines tokenized since the last call, <see cref="LoadLines"/> or <see cref="Apply"/>, in
    /// order and with neighbors merged, forgetting them: their runs may differ from the ones they had.
    /// </summary>
    /// <remarks>
    /// Take them after each call that tokenizes (<see cref="Apply"/>, <see cref="GetRuns"/>,
    /// <see cref="GetLineRuns"/>, <see cref="TokenizeFor"/>): an edit moves the lines, and
    /// <see cref="Apply"/> forgets the ones not taken before it.
    /// </remarks>
    public LineRange[] TakeTokenizedLines() {
        if (tokenizedLines.Count == 0) {
            return [];
        }

        LineRange[] taken = [.. tokenizedLines];
        tokenizedLines.Clear();
        return taken;
    }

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
        tokenizedLines.Clear();
    }

    /// <summary>
    /// Tokenizes the next lines not yet tokenized, or whose runs an edit made out of date, for about
    /// <paramref name="budget"/>: at least one line, and no more once the time is up.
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
    /// shifts the lines after it, and tokenizes again from <see cref="TextChange.FirstLine"/> until a
    /// line after the change ends in the state it ended in before, but at once only as far as
    /// <paramref name="lastLine"/>.
    /// </summary>
    /// <remarks>
    /// The lines after <paramref name="lastLine"/> whose state the edit may have changed keep the
    /// runs they had until <see cref="TokenizeFor"/> or a call asking for them gets to them, and
    /// they aren't <see cref="IsTokenized"/> until then. The lines this call tokenized, and those the
    /// calls after it tokenize, are in <see cref="TakeTokenizedLines"/>.
    /// </remarks>
    /// <param name="change">The edit, from <see cref="TextChangeTracker.Update"/>.</param>
    /// <param name="newText">The whole document after the edit.</param>
    /// <param name="lastLine">
    /// The last line to tokenize at once, counted from 0 in the document after the edit: the last
    /// line in view. Past the document's end, every line that needs it is tokenized at once.
    /// </param>
    /// <returns>
    /// The lines from the change's first to the last one this call tokenized, or to the last one
    /// the change touched if that's further: the lines whose colors may differ from the ones shown
    /// now, though the edit may have changed more after them.
    /// </returns>
    public LineRange Apply(TextChange change, string newText, int lastLine) {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(newText);
        ArgumentOutOfRangeException.ThrowIfNegative(change.FirstLine, nameof(change));
        ArgumentOutOfRangeException.ThrowIfNegative(lastLine);
        if (change.FirstLine + change.RemovedLineCount >= lines.Count) {
            throw new ArgumentOutOfRangeException(
                nameof(change),
                $"The change ends on line {change.FirstLine + change.RemovedLineCount}, "
                    + $"but the document has {lines.Count} lines."
            );
        }

        // Taken after each call, or about lines as they were before this edit.
        tokenizedLines.Clear();
        text = newText;
        var first = change.FirstLine;
        var firstStart = lines[first].Start;

        // The entry of the line the removed text ends on stays: the line after it was tokenized
        // from the state it ended in, which the last changed line's new end state is compared with.
        // The entries before it go, and one new entry for each inserted line break goes in before it.
        lines.RemoveRange(first, change.RemovedLineCount);
        lines.InsertRange(first, Enumerable.Range(0, change.InsertedLineCount).Select(_ => new TokenizedLine()));
        var lastChanged = first + change.InsertedLineCount;

        // The changed lines: the first starts where it did, and each of the others after a line
        // break of the inserted text. None of them holds its text's runs.
        lines[first].Start = firstStart;
        lines[lastChanged].IsTokenized = false;
        var breakAt = change.InsertedText.IndexOf(ControlText.LineBreak);
        for (var line = first + 1; line <= lastChanged; line++) {
            lines[line].Start = change.Start + breakAt + 1;
            breakAt = change.InsertedText.IndexOf(ControlText.LineBreak, breakAt + 1);
        }

        var shift = change.InsertedText.Length - change.RemovedLength;
        for (var line = lastChanged + 1; line < lines.Count; line++) {
            lines[line].Start += shift;
        }

        // The lines before the change are as they were; the first changed line isn't tokenized.
        TokenizedLineCount = Math.Min(TokenizedLineCount, first);
        var lastTokenized = TokenizeThrough(Math.Min(lastLine, lines.Count - 1));
        return new LineRange(first, Math.Max(lastChanged, lastTokenized));
    }

    /// <summary>
    /// The colors of the lines from <paramref name="firstLine"/> to <paramref name="lastLine"/>,
    /// both included, tokenizing first whatever lines up to <paramref name="lastLine"/> aren't yet,
    /// or are out of date.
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
    /// lines up to it aren't yet, or are out of date.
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

    /// <summary>
    /// Tokenizes the lines up to <paramref name="lastLine"/> that aren't tokenized, or whose runs
    /// are out of date, from the first of them on.
    /// </summary>
    /// <returns>The last line tokenized, or -1 if every line up to it was tokenized already.</returns>
    private int TokenizeThrough(int lastLine) {
        var lastTokenized = -1;
        while (TokenizedLineCount <= lastLine) {
            var state = TokenizedLineCount == 0 ? null : lines[TokenizedLineCount - 1].EndState;
            Tokenize(TokenizedLineCount, state);
            lastTokenized = TokenizedLineCount;
            TokenizedLineCount++;
            SkipLinesUpToDate();
        }

        return lastTokenized;
    }

    /// <summary>
    /// Moves <see cref="TokenizedLineCount"/> past the lines after it whose runs are up to date:
    /// each tokenized from its text as it is now, in the state the line before it ends in now. This
    /// is where tokenizing again after an edit stops once the state settles.
    /// </summary>
    private void SkipLinesUpToDate() {
        while (TokenizedLineCount < lines.Count) {
            var line = lines[TokenizedLineCount];
            var state = TokenizedLineCount == 0 ? null : lines[TokenizedLineCount - 1].EndState;
            // The same object when the two were tokenized one after the other.
            if (!line.IsTokenized || !(ReferenceEquals(line.StartState, state) || Equals(line.StartState, state))) {
                return;
            }

            TokenizedLineCount++;
        }
    }

    /// <summary>
    /// Tokenizes <paramref name="line"/> from <paramref name="startState"/>, stores its runs and the
    /// states at its start and its end, and adds it to <see cref="TakeTokenizedLines"/>.
    /// </summary>
    private void Tokenize(int line, IStateStack? startState) {
        var entry = lines[line];
        var length = GetLineEnd(line) - entry.Start;
        var result = grammar.TokenizeLine(text.AsMemory(entry.Start, length), startState, lineTimeLimit);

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
        entry.StartState = startState;
        entry.EndState = result.RuleStack;
        entry.IsTokenized = true;
        if (tokenizedLines.Count > 0 && tokenizedLines[^1].Last == line - 1) {
            tokenizedLines[^1] = tokenizedLines[^1] with { Last = line };
        } else {
            tokenizedLines.Add(new LineRange(line, line));
        }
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
