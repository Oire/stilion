using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Text;

/// <summary>
/// One edit of the text, as a single changed range: <paramref name="RemovedText"/> at
/// <paramref name="Start"/> was replaced with <paramref name="InsertedText"/>.
/// </summary>
/// <param name="Start">Where the change starts, as a position in the text before and after it.</param>
/// <param name="RemovedText">The text removed from the old text; empty for a pure insertion.</param>
/// <param name="InsertedText">The text put in its place; empty for a pure deletion.</param>
/// <param name="FirstLine">The line, counted from 0, that <paramref name="Start"/> is on.</param>
/// <param name="RemovedLineCount">How many line breaks <paramref name="RemovedText"/> holds.</param>
/// <param name="InsertedLineCount">How many line breaks <paramref name="InsertedText"/> holds.</param>
public sealed record TextChange(
    int Start,
    string RemovedText,
    string InsertedText,
    int FirstLine,
    int RemovedLineCount,
    int InsertedLineCount
) {
    /// <summary>How many characters of the old text were removed: the length of <see cref="RemovedText"/>.</summary>
    public int RemovedLength => RemovedText.Length;

    /// <summary>
    /// How many characters before <see cref="Start"/> the edit may really have started. Comparing
    /// two texts puts a change as far right as it goes, but typing <c>=</c> after <c>x </c> in
    /// <c>x = 1</c> may as well have inserted the first <c>=</c> as the second, and the control
    /// gives a typed character the format of the one before it. So for an insertion or a deletion
    /// that could slide left, this is how far it could; for a replacement, whose start can't be
    /// told, it reaches back to the start of its line, which covers text pasted over a selection on
    /// one line that starts like the selection did. 0 when the change can only be where it is.
    /// </summary>
    public int SlideLength { get; init; }

    /// <summary>
    /// The same edit, started <see cref="SlideLength"/> characters earlier: the characters it could
    /// have slid over count as removed and inserted again, so every character the control may have
    /// given another format is in it.
    /// </summary>
    /// <param name="newText">The whole text after the edit.</param>
    public TextChange IncludingSlide(string newText) {
        ArgumentNullException.ThrowIfNull(newText);
        if (SlideLength == 0) {
            return this;
        }

        return IncludingSlid(newText.AsSpan(Start - SlideLength, SlideLength));
    }

    /// <summary>
    /// The same edit, started <see cref="SlideLength"/> characters earlier, with
    /// <paramref name="slid"/> the characters it could have slid over: the same before and after
    /// the edit, just before <see cref="Start"/>.
    /// </summary>
    internal TextChange IncludingSlid(ReadOnlySpan<char> slid) {
        var breaks = slid.Count(ControlText.LineBreak);
        return new TextChange(
            Start - slid.Length,
            String.Concat(slid, RemovedText),
            String.Concat(slid, InsertedText),
            FirstLine - breaks,
            RemovedLineCount + breaks,
            InsertedLineCount + breaks
        );
    }
}
