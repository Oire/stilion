namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>
/// A stream over a real file that writes the first <c>bytesBeforeFailing</c> bytes it's given and
/// then throws, as a full disk or a lost share would partway through a write.
/// </summary>
internal sealed class FailingStream(Stream inner, int bytesBeforeFailing): Stream {
    private int written;

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => inner.Length;

    public override long Position {
        get => inner.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush() => inner.Flush();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer) {
        var allowed = Math.Min(buffer.Length, bytesBeforeFailing - written);
        inner.Write(buffer[..allowed]);
        written += allowed;
        if (allowed < buffer.Length) {
            throw new IOException("There is not enough space on the disk.");
        }
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) {
        Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
