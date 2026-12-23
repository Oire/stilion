using System.Security.Cryptography;

namespace Oire.Stilion.Documents;

/// <summary>
/// What a file held, told apart by its length and its SHA-256: the bytes the app last read from a
/// document's file or wrote to it (<see cref="Document.DiskContent"/>), so a change on disk that
/// brings the same bytes, the app's own save above all, is told from someone else's.
/// </summary>
/// <param name="Length">How many bytes the file held.</param>
/// <param name="Hash">Their SHA-256, in hexadecimal.</param>
internal sealed record ContentFingerprint(long Length, string Hash) {
    /// <summary>The fingerprint of <paramref name="bytes"/>.</summary>
    public static ContentFingerprint Of(ReadOnlySpan<byte> bytes) =>
        new(bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
}
