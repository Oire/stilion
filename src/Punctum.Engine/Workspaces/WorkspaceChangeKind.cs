namespace Oire.Punctum.Engine.Workspaces;

/// <summary>What happened to a path a workspace watch reports.</summary>
public enum WorkspaceChangeKind {
    /// <summary>A file or folder that wasn't there is there now.</summary>
    Created,

    /// <summary>A file or folder that was there isn't any more.</summary>
    Deleted,

    /// <summary>
    /// Something is at the path, and it may not be what was there before: its content changed, or
    /// it was replaced (a save through a temporary file renamed over it), or it is new and the
    /// watch can't tell. A consumer that keeps the folder's items adds it when it doesn't know it.
    /// </summary>
    Changed,

    /// <summary>
    /// The file or folder at <see cref="WorkspaceChange.OldPath"/> is now at
    /// <see cref="WorkspaceChange.Path"/>, in place of anything that was there.
    /// </summary>
    Renamed,

    /// <summary>
    /// The watch lost track (its buffer overflowed, or the watcher failed): anything under
    /// <see cref="WorkspaceChange.Path"/>, the watched folder, may have changed, and a consumer
    /// reloads what it shows of it. A batch with a rescan holds nothing else.
    /// </summary>
    Rescan,
}
