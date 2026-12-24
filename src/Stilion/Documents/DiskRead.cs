using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Documents;

/// <summary>
/// What <see cref="DiskChangeWatcher"/> found when it read a document's file on disk: nothing there,
/// a file too large to reload, or for the memory there is, or its bytes with their fingerprint, decoded when
/// they were news.
/// </summary>
/// <param name="Content">The fingerprint of the bytes; null when nothing was read.</param>
/// <param name="File">
/// The bytes decoded; null when nothing was read, or the bytes were what the app last read or wrote.
/// </param>
/// <param name="Bytes">The bytes; null when nothing was read.</param>
/// <param name="IsGone">Whether nothing is at the path, or a folder is.</param>
/// <param name="IsOutOfMemory">Whether there was too little memory to read it.</param>
internal sealed record DiskRead(
    ContentFingerprint? Content,
    DecodedTextFile? File,
    byte[]? Bytes,
    bool IsGone = false,
    bool IsOutOfMemory = false
) {
    /// <summary>Nothing is at the path, or a folder is: the file was deleted.</summary>
    public static DiskRead Gone { get; } = new(null, null, null, IsGone: true);

    /// <summary>A file over the largest size that is loaded again by itself.</summary>
    public static DiskRead TooLarge { get; } = new(null, null, null);

    /// <summary>A file there was too little memory to read.</summary>
    public static DiskRead OutOfMemory { get; } = new(null, null, null, IsOutOfMemory: true);
}
