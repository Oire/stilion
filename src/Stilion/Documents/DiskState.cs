namespace Oire.Stilion.Documents;

/// <summary>
/// What a document's file holds on disk next to what the app last read from it or wrote to it
/// (<see cref="Document.DiskContent"/>), as a save checks it before writing.
/// </summary>
internal enum DiskState {
    /// <summary>Nothing is there.</summary>
    Missing,

    /// <summary>What the app last read or wrote.</summary>
    AsKnown,

    /// <summary>
    /// Something else: other bytes, a file too large to have been read, or a file where the app
    /// knew of none.
    /// </summary>
    Changed,

    /// <summary>It couldn't be looked at or read: it can't be told from a file changed.</summary>
    Unreadable,

    /// <summary>A folder is there: there is nothing to write over, and a write fails and says why.</summary>
    Folder,
}
