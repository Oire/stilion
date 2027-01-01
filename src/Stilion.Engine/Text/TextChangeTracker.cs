using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Text;

/// <summary>
/// Keeps a shadow copy of a text and turns each new version of it into the one range that changed,
/// found by comparing the two versions from the start and from the end, and keeps the text's lines
/// (<see cref="Lines"/>) up to date with each change.
/// </summary>
/// <remarks>
/// <para>
/// Lines are separated by <see cref="ControlText.LineBreak"/> alone. The change is put as far right
/// as it goes; <see cref="TextChange.SlideLength"/> says how far left it may really have started.
/// </para>
/// <para>
/// The shadow copy is kept in chunks (<see cref="TextRope"/>), so taking a change in costs what it
/// inserted and removed, not the size of the text. Given the whole new text
/// (<see cref="Update(String)"/>), comparing it costs the whole text; told where the edit can be
/// (<see cref="UpdateWithin"/>), only that stretch is compared, and the change is the same as
/// comparing the whole text would give.
/// </para>
/// <para>
/// An update that fails, as when the memory runs out, leaves the shadow copy and its lines as they were, so the next one
/// finds both edits as one change.
/// </para>
/// </remarks>
public sealed class TextChangeTracker {
    private readonly TextRope text;

    /// <summary>Starts with <paramref name="text"/>.</summary>
    /// <param name="text">The text as it is now.</param>
    public TextChangeTracker(string text) : this(text, TextRope.MaxChunkLength) { }

    /// <summary>Starts with <paramref name="text"/>, kept in chunks of at most <paramref name="maxChunkLength"/> characters.</summary>
    /// <remarks>For tests, which cross the chunks' edges with short texts.</remarks>
    internal TextChangeTracker(string text, int maxChunkLength) {
        ArgumentNullException.ThrowIfNull(text);

        this.text = new TextRope(text, maxChunkLength);
        Lines = new LineMap(text);
    }

    /// <summary>
    /// The shadow copy: the text as of the last update. Each read builds the string, which costs
    /// the whole text.
    /// </summary>
    public string Text => text.ToString();

    /// <summary>How many characters the shadow copy has.</summary>
    public int Length => text.Length;

    /// <summary>
    /// The shadow copy's lines, moved along with each change before the update returns it. The same
    /// object for the tracker's life, <see cref="Reset"/> included.
    /// </summary>
    public LineMap Lines { get; }

    /// <summary>Starts over with <paramref name="newText"/>, finding no change.</summary>
    /// <param name="newText">The text as it is now.</param>
    public void Reset(string newText) {
        ArgumentNullException.ThrowIfNull(newText);

        text.Reset(newText);
        Lines.Reset(newText);
    }

    /// <summary>The <paramref name="length"/> characters of the shadow copy at <paramref name="start"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The characters aren't all in the text.</exception>
    public string GetText(int start, int length) => text.Substring(start, length);

    /// <summary>
    /// Compares <paramref name="newText"/> with the shadow copy, then makes it the new shadow copy.
    /// </summary>
    /// <param name="newText">The whole text after the edit.</param>
    /// <returns>The range that changed, or <see langword="null"/> when the text is the same.</returns>
    public TextChange? Update(string newText) {
        ArgumentNullException.ThrowIfNull(newText);

        return Apply(Find(new EditedText(text, 0, newText, newText.Length - text.Length)));
    }

    /// <summary>
    /// Like <see cref="Update(String)"/>, for an edit made while <paramref name="selectionLength"/>
    /// characters at <paramref name="selectionStart"/> were selected. The control gives text that
    /// replaces a selection one format, all of it, so when the edit touches the selection, or the
    /// text is the same (text pasted over itself), the whole selection counts as replaced, even
    /// where the two texts agree.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The edit touches the selection when any place it may have been made, its slide included
    /// (<see cref="TextChange.SlideLength"/>), does: comparing the texts puts it as far right as it
    /// goes, which may be past the selection's end when what was pasted ends like the text after
    /// the selection (a line break pasted before a line break). Text replacing a selection always
    /// starts at or after the selection's start, so only that end needs the slide.
    /// </para>
    /// <para>
    /// A selection that no longer is (one remembered before a change it missed) only makes the
    /// change wider than it was: what it says is still true of the two texts.
    /// </para>
    /// </remarks>
    /// <param name="newText">The whole text after the edit.</param>
    /// <param name="selectionStart">Where the selection started, in the text before the edit.</param>
    /// <param name="selectionLength">How many characters were selected; 0 for none.</param>
    /// <returns>
    /// The range that changed, or <see langword="null"/> when the text is the same and nothing was
    /// selected.
    /// </returns>
    public TextChange? Update(string newText, int selectionStart, int selectionLength) {
        ArgumentNullException.ThrowIfNull(newText);

        var edited = new EditedText(text, 0, newText, newText.Length - text.Length);
        return Apply(WidenToSelection(edited, Find(edited), selectionStart, selectionLength));
    }

    /// <summary>
    /// Like <see cref="Update(String, Int32, Int32)"/>, for an edit known to lie inside the
    /// <paramref name="oldLength"/> characters of the shadow copy at <paramref name="start"/>, which
    /// now read <paramref name="newText"/>: the text after the edit is the shadow copy with that
    /// stretch replaced. Gives the same change as comparing the whole new text would, and costs
    /// only the stretch, the change and its slide.
    /// </summary>
    /// <remarks>
    /// The stretch may be wider than the edit, as long as it holds all of it: what agrees at either
    /// end of it is found and left out of the change, and so is what agrees beyond it, as comparing
    /// the whole texts would.
    /// </remarks>
    /// <param name="start">Where the stretch starts, in the text before and after the edit.</param>
    /// <param name="oldLength">How many characters the stretch had before the edit.</param>
    /// <param name="newText">What the stretch holds after the edit.</param>
    /// <param name="selectionStart">Where the selection started, in the text before the edit.</param>
    /// <param name="selectionLength">How many characters were selected; 0 for none.</param>
    /// <returns>
    /// The range that changed, or <see langword="null"/> when the text is the same and nothing was
    /// selected.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The stretch isn't all in the shadow copy.</exception>
    public TextChange? UpdateWithin(int start, int oldLength, string newText, int selectionStart, int selectionLength) {
        ArgumentNullException.ThrowIfNull(newText);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(oldLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, text.Length - oldLength, nameof(start));

        var edited = new EditedText(text, start, newText, newText.Length - oldLength);
        return Apply(WidenToSelection(edited, Find(edited), selectionStart, selectionLength));
    }

    /// <summary>
    /// <paramref name="change"/>, the one the last update returned, with its slide
    /// (<see cref="TextChange.IncludingSlide"/>), the characters it slid over read from the shadow
    /// copy rather than from the whole text.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The slide reaches outside the shadow copy.</exception>
    public TextChange IncludeSlide(TextChange change) {
        ArgumentNullException.ThrowIfNull(change);
        if (change.SlideLength == 0) {
            return change;
        }

        var start = change.Start - change.SlideLength;
        return change.IncludingSlid(text.Substring(start, change.SlideLength));
    }

    /// <summary>
    /// The range that changed between the shadow copy and <paramref name="edited"/>, as comparing
    /// the two whole texts from the start and from the end finds it, reading the new text only
    /// where it differs from the old one.
    /// </summary>
    private TextChange? Find(EditedText edited) {
        var oldLength = text.Length;
        var newLength = edited.Length;
        var shorter = Math.Min(oldLength, newLength);

        // Everything before the window is the same in both.
        var prefix = edited.WindowStart;
        prefix += text.CommonPrefixLength(prefix, edited.Window);
        if (prefix == edited.WindowEnd) {
            // All of the window agrees: what comes after it is the old text, moved.
            while (prefix < shorter && text[prefix] == edited[prefix]) {
                prefix++;
            }
        }

        if (prefix == oldLength && prefix == newLength) {
            return null;
        }

        // Never split a surrogate pair: if the common start ends between a high and a low
        // surrogate, the pair belongs to the change.
        if (prefix > 0 && Char.IsHighSurrogate(text[prefix - 1])) {
            prefix--;
        }

        // The common end may only use what the common start left over in the shorter text, so the
        // two never overlap: "aa" to "aaa" is one inserted "a", not a negative range.
        var maxSuffix = shorter - prefix;
        // Everything after the window is the same in both.
        var suffix = Math.Min(newLength - edited.WindowEnd, maxSuffix);
        if (suffix < maxSuffix) {
            // Here the suffix is exactly what follows the window, so the window ends where it starts.
            var windowPart = edited.Window.AsSpan();
            var common = text.CommonSuffixLength(oldLength - suffix, windowPart, maxSuffix - suffix);
            suffix += common;
            if (common == windowPart.Length) {
                // All of the window agrees: what comes before it is the old text.
                while (suffix < maxSuffix && text[oldLength - 1 - suffix] == edited[newLength - 1 - suffix]) {
                    suffix++;
                }
            }
        }

        // The same for the common end starting between a high and a low surrogate.
        if (suffix > 0 && Char.IsLowSurrogate(text[oldLength - suffix])) {
            suffix--;
        }

        return Create(edited, prefix, oldLength - suffix);
    }

    /// <summary>
    /// <paramref name="change"/>, widened to the whole selection when it touches it or the text is
    /// the same (see <see cref="Update(String, Int32, Int32)"/>).
    /// </summary>
    private TextChange? WidenToSelection(EditedText edited, TextChange? change, int selectionStart, int selectionLength) {
        // Only the part of the selection inside the old text.
        var start = Math.Clamp(selectionStart, 0, text.Length);
        var end = (int)Math.Clamp((long)selectionStart + selectionLength, start, text.Length);
        if (start == end) {
            return change;
        }

        if (change is not null) {
            var changeEnd = change.Start + change.RemovedLength;
            if (end < change.Start - change.SlideLength || changeEnd < start) {
                // An edit elsewhere: the selection wasn't what it replaced.
                return change;
            }

            start = Math.Min(start, change.Start);
            end = Math.Max(end, changeEnd);
        }

        return Create(edited, start, end);
    }

    /// <summary>Makes <paramref name="change"/> part of the shadow copy and its lines, and returns it.</summary>
    private TextChange? Apply(TextChange? change) {
        if (change is not null) {
            // The lines with the text, or neither.
            text.Replace(change.Start, change.RemovedLength, change.InsertedText, () => Lines.Apply(change));
        }

        return change;
    }

    /// <summary>
    /// The change that replaced the old text from <paramref name="start"/> up to
    /// <paramref name="oldEnd"/>, the two texts being the same before and after it.
    /// </summary>
    private TextChange Create(EditedText edited, int start, int oldEnd) {
        var removed = text.Substring(start, oldEnd - start);
        var inserted = edited.Substring(start, oldEnd + edited.Delta - start);

        return new TextChange(
            Start: start,
            RemovedText: removed,
            InsertedText: inserted,
            FirstLine: Lines.GetLine(start),
            RemovedLineCount: removed.AsSpan().Count(ControlText.LineBreak),
            InsertedLineCount: inserted.AsSpan().Count(ControlText.LineBreak)
        ) {
            SlideLength = GetSlideLength(edited, start, removed.Length, inserted.Length),
        };
    }

    /// <summary>
    /// How many characters before <paramref name="start"/> the edit may really have started (see
    /// <see cref="TextChange.SlideLength"/>).
    /// </summary>
    private int GetSlideLength(EditedText edited, int start, int removedLength, int insertedLength) {
        if (removedLength > 0 && insertedLength > 0) {
            // A replacement: anything from the start of the line may have been part of it.
            return start - (text.LastIndexOf(ControlText.LineBreak, start) + 1);
        }

        // An insertion slides left while the character before it is the last one it inserted, and
        // a deletion while the character before it is the last one it removed.
        var slide = 0;
        Func<int, char> at = insertedLength > 0 ? index => edited[index] : index => text[index];
        var length = insertedLength > 0 ? insertedLength : removedLength;
        while (start - slide > 0 && at(start - slide - 1) == at(start - slide - 1 + length)) {
            slide++;
        }

        // Never start between a high and a low surrogate.
        if (slide > 0 && start - slide > 0 && Char.IsLowSurrogate(at(start - slide))) {
            slide++;
        }

        return slide;
    }
}
