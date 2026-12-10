using Oire.Punctum.Utils.Constants;

namespace Oire.Punctum.Editing;

/// <summary>
/// Keeps a shadow copy of a text and turns each new version of it into the one range that changed,
/// found by comparing the two versions from the start and from the end.
/// </summary>
/// <remarks>
/// Lines are separated by <see cref="ControlText.LineBreak"/> alone. The change is put as far right
/// as it goes; <see cref="TextChange.SlideLength"/> says how far left it may really have started.
/// </remarks>
/// <param name="text">The text as it is now.</param>
internal sealed class TextChangeTracker(string text) {

    /// <summary>The shadow copy: the text as of the last <see cref="Update"/>.</summary>
    public string Text { get; private set; } = text ?? throw new ArgumentNullException(nameof(text));

    /// <summary>
    /// Compares <paramref name="newText"/> with the shadow copy, then makes it the new shadow copy.
    /// </summary>
    /// <param name="newText">The whole text after the edit.</param>
    /// <returns>The range that changed, or <see langword="null"/> when the text is the same.</returns>
    public TextChange? Update(string newText) {
        ArgumentNullException.ThrowIfNull(newText);

        var oldText = Text;
        Text = newText;

        var oldSpan = oldText.AsSpan();
        var newSpan = newText.AsSpan();
        var prefix = oldSpan.CommonPrefixLength(newSpan);

        if (prefix == oldSpan.Length && prefix == newSpan.Length) {
            return null;
        }

        // Never split a surrogate pair: if the common start ends between a high and a low
        // surrogate, the pair belongs to the change.
        if (prefix > 0 && Char.IsHighSurrogate(oldSpan[prefix - 1])) {
            prefix--;
        }

        // The common end may only use what the common start left over in the shorter text, so the
        // two never overlap: "aa" to "aaa" is one inserted "a", not a negative range.
        var maxSuffix = Math.Min(oldSpan.Length, newSpan.Length) - prefix;
        var suffix = CommonSuffixLength(oldSpan[prefix..], newSpan[prefix..], maxSuffix);

        // The same for the common end starting between a high and a low surrogate.
        if (suffix > 0 && Char.IsLowSurrogate(oldSpan[^suffix])) {
            suffix--;
        }

        var removed = oldSpan[prefix..^suffix];
        var inserted = newSpan[prefix..^suffix];

        return new TextChange(
            Start: prefix,
            RemovedLength: removed.Length,
            InsertedText: inserted.ToString(),
            FirstLine: oldSpan[..prefix].Count(ControlText.LineBreak),
            RemovedLineCount: removed.Count(ControlText.LineBreak),
            InsertedLineCount: inserted.Count(ControlText.LineBreak)
        ) {
            SlideLength = GetSlideLength(oldSpan, newSpan, prefix, removed.Length, inserted.Length),
        };
    }

    /// <summary>
    /// How many characters before <paramref name="start"/> the edit may really have started (see
    /// <see cref="TextChange.SlideLength"/>).
    /// </summary>
    private static int GetSlideLength(
        ReadOnlySpan<char> oldText,
        ReadOnlySpan<char> newText,
        int start,
        int removedLength,
        int insertedLength
    ) {
        if (removedLength > 0 && insertedLength > 0) {
            // A replacement: anything from the start of the line may have been part of it.
            return start - (oldText[..start].LastIndexOf(ControlText.LineBreak) + 1);
        }

        // An insertion slides left while the character before it is the last one it inserted, and
        // a deletion while the character before it is the last one it removed.
        var text = insertedLength > 0 ? newText : oldText;
        var length = insertedLength > 0 ? insertedLength : removedLength;
        var slide = 0;
        while (start - slide > 0 && text[start - slide - 1] == text[start - slide - 1 + length]) {
            slide++;
        }

        // Never start between a high and a low surrogate.
        if (slide > 0 && start - slide > 0 && Char.IsLowSurrogate(text[start - slide])) {
            slide++;
        }

        return slide;
    }

    /// <summary>How many characters, at most <paramref name="max"/>, the two texts end with in common.</summary>
    private static int CommonSuffixLength(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int max) {
        var length = 0;
        while (length < max && left[left.Length - 1 - length] == right[right.Length - 1 - length]) {
            length++;
        }

        return length;
    }
}
