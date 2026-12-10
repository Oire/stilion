namespace Oire.Punctum.Editing;

/// <summary>
/// Keeps a shadow copy of a text and turns each new version of it into the one range that changed,
/// found by comparing the two versions from the start and from the end.
/// </summary>
/// <remarks>
/// Lines are separated by <c>\n</c> alone: the RichEdit control gives its text that way, never with
/// <c>\r\n</c>, so a <c>\r</c> is an ordinary character here.
/// </remarks>
/// <param name="text">The text as it is now.</param>
internal sealed class TextChangeTracker(string text) {
    private const char LineBreak = '\n';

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
            FirstLine: oldSpan[..prefix].Count(LineBreak),
            RemovedLineCount: removed.Count(LineBreak),
            InsertedLineCount: inserted.Count(LineBreak)
        );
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
