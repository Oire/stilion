namespace Oire.Stilion.Engine.Text;

/// <summary>
/// A text kept in chunks of at most <see cref="MaxChunkLength"/> characters, so an edit rebuilds
/// only the chunks it touches: its cost is what it inserted, a chunk or two, and a pass over the
/// list of chunks, whatever the size of the text (a 100 MB text has about 13,000 chunks).
/// </summary>
/// <remarks>
/// <para>
/// A flat rope: one level of chunks, each its own array, with where each starts. A gap buffer would
/// be simpler, but its first edit far from the last moves everything between them, up to the whole
/// text (15 ms at 100 MB, measured, more when the memory isn't paged in); a piece table grows with
/// every edit, and finding a place in it slows as it does. Here the chunks only split when an edit
/// overflows one, so there are never more than the text's size needs plus one for each split.
/// </para>
/// <para>Not thread-safe: reading remembers the last chunk read, for reading along the text.</para>
/// </remarks>
internal sealed class TextRope {
    /// <summary>The most characters a chunk holds: 16 KB, a chunk rebuilt per edit costs about a microsecond.</summary>
    internal const int MaxChunkLength = 8192;

    /// <summary>How many characters the blocks compared at once from the end are.</summary>
    private const int SuffixBlockLength = 64;

    private readonly int maxChunkLength;
    private readonly List<char[]> chunks = [];

    /// <summary>Where each chunk starts in the text.</summary>
    private readonly List<int> starts = [];

    /// <summary>The chunk read last, or -1.</summary>
    private int lastRead = -1;

    /// <summary>Holds <paramref name="text"/>.</summary>
    public TextRope(string text) : this(text, MaxChunkLength) { }

    /// <summary>Holds <paramref name="text"/> in chunks of at most <paramref name="maxChunkLength"/> characters.</summary>
    /// <remarks>For tests, which cross chunks' edges with short texts.</remarks>
    internal TextRope(string text, int maxChunkLength) {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChunkLength, 1);

        this.maxChunkLength = maxChunkLength;
        Reset(text);
    }

    /// <summary>How many characters the text has.</summary>
    public int Length { get; private set; }

    /// <summary>How many chunks hold the text.</summary>
    internal int ChunkCount => chunks.Count;

    /// <summary>The character at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the text.</exception>
    public char this[int index] {
        get {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);

            if (lastRead < 0 || index < starts[lastRead] || index >= starts[lastRead] + chunks[lastRead].Length) {
                lastRead = FindChunk(index);
            }

            return chunks[lastRead][index - starts[lastRead]];
        }
    }

    /// <summary>Holds <paramref name="text"/> in place of the text it held.</summary>
    public void Reset(string text) {
        ArgumentNullException.ThrowIfNull(text);

        chunks.Clear();
        starts.Clear();
        Length = 0;
        lastRead = -1;
        Replace(0, 0, text);
    }

    /// <summary>
    /// Replaces the <paramref name="removedLength"/> characters at <paramref name="start"/> with
    /// <paramref name="inserted"/>. When it fails, as when the memory runs out, the text is as it was.
    /// </summary>
    /// <param name="start">Where the characters to remove start.</param>
    /// <param name="removedLength">How many there are.</param>
    /// <param name="inserted">What goes in their place.</param>
    /// <param name="beforeChange">
    /// Run once nothing here can fail any more, just before the text changes, for what must change with it: when it throws,
    /// the text stays as it was. Not run when there's nothing to replace.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The characters to remove aren't all in the text.</exception>
    public void Replace(int start, int removedLength, ReadOnlySpan<char> inserted, Action? beforeChange = null) {
        CheckRange(start, removedLength);
        if (removedLength == 0 && inserted.IsEmpty) {
            return;
        }

        // The chunks the edit touches, from the one it starts in to the one its last removed
        // character is in: what they keep before and after it, with the inserted text between,
        // becomes the new chunks in their place.
        int first;
        int last;
        ReadOnlySpan<char> before;
        ReadOnlySpan<char> after;
        if (chunks.Count == 0) {
            first = 0;
            last = -1;
            before = [];
            after = [];
        } else {
            first = FindChunk(start);
            last = removedLength == 0 ? first : FindChunk(start + removedLength - 1);
            before = chunks[first].AsSpan(0, start - starts[first]);
            after = chunks[last].AsSpan(start + removedLength - starts[last]);
        }

        var total = before.Length + inserted.Length + after.Length;
        var count = (total + maxChunkLength - 1) / maxChunkLength;
        var pieces = new char[count][];
        var taken = 0;
        for (var index = 0; index < count; index++) {
            // Even pieces, so a chunk that overflows splits into halves with room to grow.
            var end = (int)((long)total * (index + 1) / count);
            var piece = new char[end - taken];
            CopyAcross(before, inserted, after, taken, piece);
            pieces[index] = piece;
            taken = end;
        }

        // All the memory it takes, before anything changes.
        var newCount = chunks.Count - (last - first + 1) + count;
        chunks.EnsureCapacity(newCount);
        starts.EnsureCapacity(newCount);
        beforeChange?.Invoke();

        chunks.RemoveRange(first, last - first + 1);
        chunks.InsertRange(first, pieces);
        Length += inserted.Length - removedLength;
        lastRead = -1;

        starts.RemoveRange(first, starts.Count - first);
        var position = first == 0 ? 0 : starts[first - 1] + chunks[first - 1].Length;
        for (var index = first; index < chunks.Count; index++) {
            starts.Add(position);
            position += chunks[index].Length;
        }
    }

    /// <summary>The <paramref name="length"/> characters at <paramref name="start"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The characters aren't all in the text.</exception>
    public string Substring(int start, int length) {
        CheckRange(start, length);
        if (length == 0) {
            return String.Empty;
        }

        return String.Create(length, (Rope: this, Start: start), static (span, state) => state.Rope.CopyTo(state.Start, span));
    }

    /// <summary>The whole text.</summary>
    public override string ToString() => Substring(0, Length);

    /// <summary>Copies the characters at <paramref name="start"/> to fill <paramref name="destination"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The characters aren't all in the text.</exception>
    public void CopyTo(int start, Span<char> destination) {
        CheckRange(start, destination.Length);
        if (destination.IsEmpty) {
            return;
        }

        var index = FindChunk(start);
        var offset = start - starts[index];
        while (!destination.IsEmpty) {
            var part = chunks[index].AsSpan(offset, Math.Min(chunks[index].Length - offset, destination.Length));
            part.CopyTo(destination);
            destination = destination[part.Length..];
            index++;
            offset = 0;
        }
    }

    /// <summary>
    /// How many characters from <paramref name="start"/> are the same as the start of
    /// <paramref name="other"/>: at most what is left of either.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is outside the text.</exception>
    public int CommonPrefixLength(int start, ReadOnlySpan<char> other) {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Length);
        if (start == Length || other.IsEmpty) {
            return 0;
        }

        var index = FindChunk(start);
        var offset = start - starts[index];
        var length = 0;
        while (index < chunks.Count && length < other.Length) {
            var part = chunks[index].AsSpan(offset);
            var rest = other[length..];
            var common = part.CommonPrefixLength(rest);
            length += common;
            if (common < part.Length) {
                break;
            }

            index++;
            offset = 0;
        }

        return length;
    }

    /// <summary>
    /// How many characters ending at <paramref name="end"/> are the same as the end of
    /// <paramref name="other"/>: at most <paramref name="max"/>, and at most what either holds.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="end"/> is outside the text.</exception>
    public int CommonSuffixLength(int end, ReadOnlySpan<char> other, int max) {
        ArgumentOutOfRangeException.ThrowIfNegative(end);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, Length);
        max = Math.Min(Math.Min(max, end), other.Length);
        if (max <= 0) {
            return 0;
        }

        var index = FindChunk(end - 1);
        var partEnd = end - starts[index];
        var length = 0;
        while (length < max) {
            var part = chunks[index].AsSpan(0, partEnd);
            var common = CommonSuffixLength(part, other[..^length], max - length);
            length += common;
            if (common < part.Length || index == 0) {
                break;
            }

            index--;
            partEnd = chunks[index].Length;
        }

        return length;
    }

    /// <summary>Where the last <paramref name="value"/> before <paramref name="end"/> is, or -1.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="end"/> is outside the text.</exception>
    public int LastIndexOf(char value, int end) {
        ArgumentOutOfRangeException.ThrowIfNegative(end);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, Length);
        if (end == 0) {
            return -1;
        }

        for (var index = FindChunk(end - 1); index >= 0; index--) {
            var partEnd = Math.Min(chunks[index].Length, end - starts[index]);
            var found = chunks[index].AsSpan(0, partEnd).LastIndexOf(value);
            if (found >= 0) {
                return starts[index] + found;
            }
        }

        return -1;
    }

    /// <summary>The chunk <paramref name="position"/> is in; the last chunk for the end of the text.</summary>
    private int FindChunk(int position) {
        var low = 0;
        var high = starts.Count - 1;
        while (low < high) {
            var middle = low + ((high - low + 1) / 2);
            if (starts[middle] <= position) {
                low = middle;
            } else {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <exception cref="ArgumentOutOfRangeException">The range isn't all in the text.</exception>
    private void CheckRange(int start, int length) {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Length - length, nameof(start));
    }

    /// <summary>
    /// Fills <paramref name="destination"/> with the characters from <paramref name="offset"/> of
    /// the three parts read one after another.
    /// </summary>
    private static void CopyAcross(
        ReadOnlySpan<char> first,
        ReadOnlySpan<char> second,
        ReadOnlySpan<char> third,
        int offset,
        Span<char> destination
    ) {
        var written = CopyPart(first, ref offset, destination);
        written += CopyPart(second, ref offset, destination[written..]);
        CopyPart(third, ref offset, destination[written..]);
    }

    /// <summary>
    /// Copies what <paramref name="part"/> has from <paramref name="offset"/> into the start of
    /// <paramref name="destination"/>, as much as fits, and returns how many characters it copied;
    /// <paramref name="offset"/> becomes where the next part is read from.
    /// </summary>
    private static int CopyPart(ReadOnlySpan<char> part, ref int offset, Span<char> destination) {
        if (offset >= part.Length) {
            offset -= part.Length;
            return 0;
        }

        var length = Math.Min(part.Length - offset, destination.Length);
        part.Slice(offset, length).CopyTo(destination);
        offset = 0;
        return length;
    }

    /// <summary>How many characters, at most <paramref name="max"/>, the two end with in common.</summary>
    private static int CommonSuffixLength(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int max) {
        max = Math.Min(max, Math.Min(left.Length, right.Length));
        var length = 0;
        // Whole blocks first, which compare many characters at a time.
        while (length + SuffixBlockLength <= max
            && left[^(length + SuffixBlockLength)..^length].SequenceEqual(right[^(length + SuffixBlockLength)..^length])) {
            length += SuffixBlockLength;
        }

        while (length < max && left[left.Length - 1 - length] == right[right.Length - 1 - length]) {
            length++;
        }

        return length;
    }
}
