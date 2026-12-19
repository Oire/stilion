using Oire.Punctum.Engine.Text;
using Oire.Punctum.Engine.Utils.Constants;

namespace Oire.Punctum.Coloring;

/// <summary>
/// Keeps, for each line of the control, the colors it shows as far as coloring knows, and whether
/// they are the colors the tokenizer gives the line now. Coloring a line then sets only the
/// stretches whose color differs from the one shown: every color RichEdit sets is work, and raised
/// UI Automation events while RichEdit's own UI Automation provider was in use (see
/// <see cref="UiaProviderBlocker"/> and <c>docs/spikes/coloring.md</c>), so no color is set twice.
/// </summary>
/// <remarks>
/// <para>
/// The lines are <paramref name="lines"/>'s: their starts are kept there alone, and a line's runs,
/// here as there, are relative to its start and cover all of it but its line break. Each edit goes
/// to <see cref="Apply"/> before <see cref="LineTokenizer.Apply"/>, while the tokenizer still has
/// the lines as they were.
/// </para>
/// <para>
/// Text an edit inserted shows in a color RichEdit chose (the format of the text next to it),
/// which coloring doesn't predict: it's shown as <see cref="UnknownColor"/>, which differs from
/// every color, so it's always colored.
/// </para>
/// </remarks>
/// <param name="lines">The tokenizer whose lines these are.</param>
internal sealed class ShownColorTracker(LineTokenizer lines) {
    /// <summary>The color shown on text an edit inserted: not a <c>COLORREF</c>, so it never matches one.</summary>
    internal const int UnknownColor = -1;

    private readonly LineTokenizer lines = lines ?? throw new ArgumentNullException(nameof(lines));
    private readonly List<ColorRun[]> shown = [[]];
    private readonly List<bool> upToDate = [false];

    /// <summary>How many lines the document has.</summary>
    public int LineCount => shown.Count;

    /// <summary>
    /// Starts over with the tokenizer's lines, just loaded, shown entirely in
    /// <paramref name="color"/>, as after <see cref="TextColorizer.SetDefaultColor"/>, and no line showing
    /// its own colors yet.
    /// </summary>
    /// <param name="color">The color all of it shows in.</param>
    public void Reset(int color) {
        shown.Clear();
        upToDate.Clear();
        for (var line = 0; line < lines.LineCount; line++) {
            var length = lines.GetLineLength(line);
            shown.Add(length > 0 ? [new ColorRun(0, length, color)] : []);
            upToDate.Add(false);
        }
    }

    /// <summary>Whether <paramref name="line"/> shows the colors the tokenizer last gave it.</summary>
    /// <param name="line">The line, counted from 0.</param>
    public bool IsUpToDate(int line) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, LineCount);

        return upToDate[line];
    }

    /// <summary>
    /// Marks <paramref name="lines"/> as no longer showing their colors, after the tokenizer
    /// re-tokenized them. What they show is kept, so coloring them later sets only what changed.
    /// </summary>
    /// <param name="lines">The lines, as <see cref="LineTokenizer.Apply"/> returns them.</param>
    public void Invalidate(LineRange lines) {
        ArgumentOutOfRangeException.ThrowIfNegative(lines.First, nameof(lines));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lines.Last, LineCount, nameof(lines));
        ArgumentOutOfRangeException.ThrowIfLessThan(lines.Last, lines.First, nameof(lines));

        for (var line = lines.First; line <= lines.Last; line++) {
            upToDate[line] = false;
        }
    }

    /// <summary>
    /// Forgets what every line shows, so coloring a line sets all of its colors: after an undo or a
    /// redo, which brings back text in the formats it had, over a span wider than the change found
    /// by comparing the texts, and whatever coloring has set since.
    /// </summary>
    public void Forget() {
        for (var line = 0; line < shown.Count; line++) {
            // No run: nothing is known to be shown, so every stretch differs.
            shown[line] = [];
            upToDate[line] = false;
        }
    }

    /// <summary>
    /// Applies one edit as the control did: the text before and after the change keeps the colors
    /// it showed, lines after it move, and the inserted text shows <see cref="UnknownColor"/>. The
    /// lines the change touched no longer show their colors. Call it before
    /// <see cref="LineTokenizer.Apply"/>.
    /// </summary>
    /// <param name="change">
    /// The edit, from <see cref="TextChangeTracker.Update"/>, with its slide included
    /// (<see cref="TextChange.IncludingSlide"/>).
    /// </param>
    /// <exception cref="InvalidOperationException">The tokenizer has a different number of lines.</exception>
    public void Apply(TextChange change) {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentOutOfRangeException.ThrowIfNegative(change.FirstLine, nameof(change));
        if (lines.LineCount != LineCount) {
            throw new InvalidOperationException(
                $"The tokenizer has {lines.LineCount} lines and the colors shown {LineCount}: they're out of step."
            );
        }

        var first = change.FirstLine;
        var last = first + change.RemovedLineCount;
        if (last >= LineCount) {
            throw new ArgumentOutOfRangeException(
                nameof(change),
                $"The change ends on line {last}, but the document has {LineCount} lines."
            );
        }

        var column = change.Start - lines.GetLineStart(first);
        var head = Slice(shown[first], 0, column);
        var tail = Slice(shown[last], change.Start + change.RemovedLength - lines.GetLineStart(last), Int32.MaxValue);

        // One new line for the text before the first inserted line break, and one after each.
        var inserted = change.InsertedText;
        List<ColorRun[]> newShown = [];
        List<ColorRun> runs = [.. head];
        var segmentStart = 0;
        while (true) {
            var breakAt = inserted.IndexOf(ControlText.LineBreak, segmentStart);
            var segmentEnd = breakAt < 0 ? inserted.Length : breakAt;
            AddRun(runs, new ColorRun(column, segmentEnd - segmentStart, UnknownColor));
            if (breakAt < 0) {
                column += segmentEnd - segmentStart;
                break;
            }

            newShown.Add([.. runs]);
            runs.Clear();
            column = 0;
            segmentStart = breakAt + 1;
        }

        foreach (var run in tail) {
            AddRun(runs, run with { Start = column + run.Start });
        }

        newShown.Add([.. runs]);

        var removedCount = last - first + 1;
        shown.RemoveRange(first, removedCount);
        upToDate.RemoveRange(first, removedCount);
        shown.InsertRange(first, newShown);
        upToDate.InsertRange(first, Enumerable.Repeat(false, newShown.Count));
    }

    /// <summary>
    /// Adds to <paramref name="differences"/> the stretches of <paramref name="line"/> whose color
    /// in <paramref name="runs"/> differs from the one shown, as document positions, neighbors of
    /// the same color merged. Nothing is recorded: call <see cref="MarkShown"/> once they're set.
    /// </summary>
    /// <param name="line">The line, counted from 0.</param>
    /// <param name="runs">
    /// The line's colors, relative to its start, as <see cref="LineTokenizer.GetLineRuns"/> gives
    /// them.
    /// </param>
    /// <param name="differences">Where the stretches to color go.</param>
    public void AddDifferences(int line, IReadOnlyList<ColorRun> runs, List<ColorRun> differences) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, LineCount);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(differences);

        var lineStart = lines.GetLineStart(line);
        var old = shown[line];
        var index = 0;
        foreach (var run in runs) {
            var position = run.Start;
            var end = position + run.Length;
            while (position < end) {
                while (index < old.Length && old[index].Start + old[index].Length <= position) {
                    index++;
                }

                int shownColor, stretchEnd;
                if (index < old.Length && old[index].Start <= position) {
                    shownColor = old[index].Color;
                    stretchEnd = Math.Min(end, old[index].Start + old[index].Length);
                } else {
                    // Past what's known to be shown: colored, as inserted text is.
                    shownColor = UnknownColor;
                    stretchEnd = index < old.Length ? Math.Min(end, old[index].Start) : end;
                }

                if (shownColor != run.Color) {
                    AddRun(differences, new ColorRun(lineStart + position, stretchEnd - position, run.Color));
                }

                position = stretchEnd;
            }
        }
    }

    /// <summary>
    /// Records that <paramref name="line"/> now shows <paramref name="runs"/>, the colors the
    /// tokenizer gives it.
    /// </summary>
    /// <param name="line">The line, counted from 0.</param>
    /// <param name="runs">The line's colors, relative to its start.</param>
    public void MarkShown(int line, IReadOnlyList<ColorRun> runs) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, LineCount);
        ArgumentNullException.ThrowIfNull(runs);

        shown[line] = [.. runs];
        upToDate[line] = true;
    }

    /// <summary>The colors shown on <paramref name="line"/>, relative to its start.</summary>
    /// <param name="line">The line, counted from 0.</param>
    internal IReadOnlyList<ColorRun> GetShown(int line) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, LineCount);

        return shown[line];
    }

    /// <summary>
    /// The part of <paramref name="runs"/> from column <paramref name="from"/> to
    /// <paramref name="to"/>, relative to <paramref name="from"/>.
    /// </summary>
    private static ColorRun[] Slice(ColorRun[] runs, int from, int to) {
        List<ColorRun> result = [];
        foreach (var run in runs) {
            var start = Math.Max(run.Start, from);
            var end = Math.Min(run.Start + run.Length, to);
            if (start < end) {
                result.Add(run with { Start = start - from, Length = end - start });
            }
        }

        return [.. result];
    }

    /// <summary>
    /// Adds <paramref name="run"/> to <paramref name="runs"/>, merging it with the last one when it
    /// follows it in the same color; an empty run is dropped.
    /// </summary>
    private static void AddRun(List<ColorRun> runs, ColorRun run) {
        if (run.Length <= 0) {
            return;
        }

        if (runs.Count > 0 && runs[^1].Color == run.Color && runs[^1].Start + runs[^1].Length == run.Start) {
            runs[^1] = runs[^1] with { Length = runs[^1].Length + run.Length };
        } else {
            runs.Add(run);
        }
    }
}
