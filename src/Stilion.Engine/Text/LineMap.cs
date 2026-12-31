using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Text;

/// <summary>
/// The lines of a text as the file has them: where each starts, split at
/// <see cref="ControlText.LineBreak"/> alone, kept up to date from each <see cref="TextChange"/>
/// without reading the whole text again. Every line or column the user sees, and every line
/// language servers are told of, is counted here, never from the control's display lines, which
/// count wrapped lines and soft line breaks (VT) too.
/// </summary>
/// <remarks>
/// <para>
/// A text of <c>n</c> line breaks has <c>n + 1</c> lines; an empty text has one empty line. A VT
/// is an ordinary character here, as it is to the tokenizer and the change tracking.
/// </para>
/// <para>
/// An edit costs the characters it inserted and removed, and the lines it added or took away, not
/// the size of the text: the lines after an edit all move by the same amount, which is kept as one
/// pending shift and moved to each next edit (as Scintilla's partitions do), so typing along a line
/// costs nothing per line after it. Finding a line is a binary search.
/// </para>
/// </remarks>
public sealed class LineMap {
    /// <summary>
    /// Each line's start, the lines after <see cref="shiftedAfter"/> short by <see cref="shift"/>:
    /// the pending move of every line after the last edit.
    /// </summary>
    private readonly List<int> starts = [0];

    private int shiftedAfter;
    private int shift;

    /// <summary>Finds the lines of <paramref name="text"/>.</summary>
    /// <param name="text">The text, its line breaks <see cref="ControlText.LineBreak"/> alone.</param>
    public LineMap(string text) => Reset(text);

    /// <summary>How many lines the text has: one more than its line breaks.</summary>
    public int LineCount => starts.Count;

    /// <summary>How many characters the text has.</summary>
    public int Length { get; private set; }

    /// <summary>Finds the lines of <paramref name="text"/> in place of the ones kept.</summary>
    /// <param name="text">The text, its line breaks <see cref="ControlText.LineBreak"/> alone.</param>
    public void Reset(string text) {
        ArgumentNullException.ThrowIfNull(text);

        starts.Clear();
        starts.Add(0);
        var position = text.IndexOf(ControlText.LineBreak);
        while (position >= 0) {
            starts.Add(position + 1);
            position = text.IndexOf(ControlText.LineBreak, position + 1);
        }

        Length = text.Length;
        shiftedAfter = 0;
        shift = 0;
    }

    /// <summary>
    /// Applies one edit: the lines whose breaks it removed go, a line for each break it inserted
    /// comes in, and the lines after it move. When it fails, as when the memory runs out, the lines are as they were.
    /// </summary>
    /// <param name="change">
    /// The edit, from <see cref="TextChangeTracker"/>, as it is or with its slide
    /// (<see cref="TextChange.IncludingSlide"/>): both give the same lines.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The change reaches past the end of the text.</exception>
    public void Apply(TextChange change) {
        ArgumentNullException.ThrowIfNull(change);
        if (change.Start < 0 || change.Start + change.RemovedLength > Length) {
            throw new ArgumentOutOfRangeException(
                nameof(change),
                $"The change removes {change.RemovedLength} characters at {change.Start}, "
                    + $"but the text has {Length}."
            );
        }

        var first = GetLine(change.Start);
        var removedLines = change.RemovedText.AsSpan().Count(ControlText.LineBreak);
        if (first + removedLines >= starts.Count) {
            throw new ArgumentOutOfRangeException(
                nameof(change),
                $"The change removes {removedLines} line breaks after line {first}, "
                    + $"but the text has {starts.Count} lines."
            );
        }

        // Every line after the first carries the pending shift now, the new ones included: they go
        // in short by it, as the others are.
        MoveShift(first);
        var inserted = change.InsertedText;
        var insertedLines = inserted.AsSpan().Count(ControlText.LineBreak);
        var newStarts = insertedLines > 0 ? new int[insertedLines] : [];
        var breakAt = -1;
        for (var index = 0; index < insertedLines; index++) {
            breakAt = inserted.IndexOf(ControlText.LineBreak, breakAt + 1);
            newStarts[index] = change.Start + breakAt + 1 - shift;
        }

        // All the memory it takes, before any line changes.
        starts.EnsureCapacity(starts.Count - removedLines + insertedLines);
        starts.RemoveRange(first + 1, removedLines);
        starts.InsertRange(first + 1, newStarts);

        // The new lines are where they belong; the lines after them move by what the edit added.
        MoveShift(first + insertedLines);
        var moved = inserted.Length - change.RemovedLength;
        shift += moved;
        Length += moved;
    }

    /// <summary>The line <paramref name="position"/> is on, counted from 0.</summary>
    /// <param name="position">A position in the text, from 0 to <see cref="Length"/>, which is on the last line.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside the text.</exception>
    public int GetLine(int position) {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, Length);

        // The last line starting at or before the position: line starts only grow.
        var low = 0;
        var high = starts.Count - 1;
        while (low < high) {
            var middle = low + ((high - low + 1) / 2);
            if (GetStart(middle) <= position) {
                low = middle;
            } else {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>Where <paramref name="line"/> starts in the text.</summary>
    /// <param name="line">The line, counted from 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">The text has no such line.</exception>
    public int GetLineStart(int line) {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, starts.Count);

        return GetStart(line);
    }

    /// <summary>How many characters <paramref name="line"/> has, without its line break.</summary>
    /// <param name="line">The line, counted from 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">The text has no such line.</exception>
    public int GetLineLength(int line) {
        var start = GetLineStart(line);
        var end = line + 1 < starts.Count ? GetStart(line + 1) - 1 : Length;
        return end - start;
    }

    /// <summary>
    /// The column <paramref name="position"/> is at, counted from 1, as the status bar shows it:
    /// the characters from its line's start, plus one. A tab is one character.
    /// </summary>
    /// <param name="position">A position in the text, from 0 to <see cref="Length"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside the text.</exception>
    public int GetColumn(int position) => position - GetStart(GetLine(position)) + 1;

    /// <summary>Where <paramref name="line"/> starts, with the pending shift.</summary>
    private int GetStart(int line) => line > shiftedAfter ? starts[line] + shift : starts[line];

    /// <summary>
    /// Makes the pending shift start after <paramref name="line"/> rather than after
    /// <see cref="shiftedAfter"/>, keeping where every line starts: the lines between the two take
    /// the shift or give it back. When that's more lines than the shift covers, the shift goes onto
    /// every line it covers, and none is pending.
    /// </summary>
    private void MoveShift(int line) {
        if (line == shiftedAfter) {
            return;
        }

        if (shift != 0 && Math.Abs(line - shiftedAfter) > starts.Count - 1 - shiftedAfter) {
            for (var index = shiftedAfter + 1; index < starts.Count; index++) {
                starts[index] += shift;
            }

            shift = 0;
        }

        if (shift != 0) {
            if (line > shiftedAfter) {
                // These lines now come before the shift: give them it.
                for (var index = shiftedAfter + 1; index <= line; index++) {
                    starts[index] += shift;
                }
            } else {
                // These lines now come after it: take it off, since reading adds it.
                for (var index = line + 1; index <= shiftedAfter; index++) {
                    starts[index] -= shift;
                }
            }
        }

        shiftedAfter = line;
    }
}
