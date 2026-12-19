using Oire.Punctum.Engine.Text;

namespace Oire.Punctum.Documents;

/// <summary>
/// What a document's file did on disk that waits to be told or asked about until its tab is current
/// and its window active (<see cref="DiskChangeWatcher"/>): it was deleted, or it changed while the
/// document had unsaved changes.
/// </summary>
/// <param name="File">The file as it was read and decoded after it changed; null when it was deleted.</param>
/// <param name="Content">The fingerprint of its bytes; null when it was deleted.</param>
internal sealed record DiskNotice(DecodedTextFile? File, ContentFingerprint? Content) {
    /// <summary>The notice of a file deleted on disk.</summary>
    public static DiskNotice Deleted { get; } = new(null, null);

    /// <summary>Whether the file was deleted, rather than changed.</summary>
    public bool IsDeleted => File is null;
}
