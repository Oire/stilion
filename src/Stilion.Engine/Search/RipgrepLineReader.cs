using System.Buffers;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// Reads the lines of what <c>rg --json</c> writes, each with no more matches than <paramref name="matchLimit"/>: a
/// minified file is one line, and a letter's millions of matches in it come as one message of gigabytes.
/// </summary>
/// <param name="output">ripgrep's standard output, which stays open.</param>
/// <param name="matchLimit">The most matches a message keeps; the rest of it is skipped as the next line is asked for.</param>
internal sealed class RipgrepLineReader(Stream output, int matchLimit) {
    private const int ChunkSize = 64 * 1024;

    /// <summary>The most memory kept for the next lines after a longer one.</summary>
    private const int KeptCapacity = 1024 * 1024;

    private readonly byte[] chunk = new byte[ChunkSize];

    /// <summary>What was read into <see cref="chunk"/> and not taken yet.</summary>
    private ReadOnlyMemory<byte> unread;

    private ArrayBufferWriter<byte> line = new();

    /// <summary>How much of <see cref="line"/> was looked through for matches.</summary>
    private int searched;

    private int matchCount;

    /// <summary>Whether the line given last was cut, so the rest of it comes before the next.</summary>
    private bool isSkipping;

    /// <summary>
    /// What each match in a message begins with. A quote in a file's text or name is escaped, so it's nowhere else.
    /// </summary>
    private static ReadOnlySpan<byte> MatchStart => "{\"match\":"u8;

    /// <summary>What ends a message after its matches.</summary>
    private static ReadOnlySpan<byte> MessageEnd => "]}}"u8;

    /// <summary>The next line without its line break, which holds until the next call; null at the end.</summary>
    public async ValueTask<ReadOnlyMemory<byte>?> ReadLineAsync(CancellationToken cancellationToken) {
        if (line.Capacity > KeptCapacity) {
            line = new ArrayBufferWriter<byte>();
        } else {
            line.ResetWrittenCount();
        }

        searched = 0;
        matchCount = 0;
        while (true) {
            if (unread.IsEmpty) {
                var count = await output.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (count == 0) {
                    // Not "? :", whose null would be an empty memory.
                    if (line.WrittenCount == 0) {
                        return null;
                    }

                    return line.WrittenMemory;
                }

                unread = chunk.AsMemory(0, count);
            }

            var end = unread.Span.IndexOf((byte)'\n');
            var part = end < 0 ? unread : unread[..end];
            unread = end < 0 ? ReadOnlyMemory<byte>.Empty : unread[(end + 1)..];
            if (isSkipping) {
                isSkipping = end < 0;
                continue;
            }

            line.Write(part.Span);
            if (CutAtLimit()) {
                // At once: gigabytes may follow, and nobody may want the next line.
                isSkipping = end < 0;
                return line.WrittenMemory;
            }

            if (end >= 0) {
                return line.WrittenMemory;
            }
        }
    }

    /// <summary>Ends the message before its first match over the limit, if that has come.</summary>
    private bool CutAtLimit() {
        while (line.WrittenSpan[searched..].IndexOf(MatchStart) is var index and >= 0) {
            var start = searched + index;
            if (matchCount == matchLimit) {
                // Without the comma before it.
                var kept = line.WrittenSpan[..(start - 1)].ToArray();
                line = new ArrayBufferWriter<byte>(kept.Length + MessageEnd.Length);
                line.Write(kept);
                line.Write(MessageEnd);
                return true;
            }

            matchCount++;
            searched = start + MatchStart.Length;
        }

        // A match may begin at the end of one part and go on in the next.
        searched = Math.Max(searched, line.WrittenCount - MatchStart.Length + 1);
        return false;
    }
}
