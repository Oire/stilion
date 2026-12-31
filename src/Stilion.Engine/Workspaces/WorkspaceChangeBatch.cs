namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// The events a watch heard since its last batch, and the changes they come to: each path once,
/// with what undid itself left out. A file created and then changed was created; one created and
/// deleted, or renamed away, never shows; one deleted and created again, or replaced by a file
/// renamed over it (a save through a temporary file), changed; a rename stays a rename through any
/// chain of them. The temporary files a <see cref="LocalWorkspace"/> writes through
/// (<see cref="TemporaryFileName"/>) never show, since a save on a slow disk may span two batches: one renamed
/// to a path changed what is there, and a file renamed to such a name is gone. Not thread-safe: the watch holds a
/// lock around it.
/// </summary>
/// <param name="folder">The watched folder, which a rescan names.</param>
internal sealed class WorkspaceChangeBatch(string folder) {
    private readonly Dictionary<string, PathHistory> histories = new(StringComparer.Ordinal);
    private readonly List<PathHistory> touched = [];
    private bool needsRescan;

    /// <summary>Whether anything was heard since the batch began, even what came to nothing.</summary>
    public bool HasEvents => needsRescan || touched.Count > 0;

    /// <summary>Adds what a watcher heard.</summary>
    /// <param name="kind">
    /// What happened; not <see cref="WorkspaceChangeKind.Rescan"/>, which <see cref="Rescan"/> adds.
    /// </param>
    /// <param name="path">The path it happened to; a rename's new path.</param>
    /// <param name="oldPath">A rename's old path; null for anything else.</param>
    public void Add(WorkspaceChangeKind kind, string path, string? oldPath = null) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (TemporaryFileName.IsAt(path)) {
            if (kind != WorkspaceChangeKind.Renamed || oldPath is null || TemporaryFileName.IsAt(oldPath)) {
                return;
            }

            (kind, path, oldPath) = (WorkspaceChangeKind.Deleted, oldPath, null);
        }

        switch (kind) {
            case WorkspaceChangeKind.Created: {
                    var history = Get(path, existedBefore: false);
                    history.Exists = true;
                    history.Item = null;
                    history.ContentChanged = false;
                    break;
                }

            case WorkspaceChangeKind.Changed: {
                    var history = Get(path, existedBefore: true);
                    // A change heard after the item went away is stale.
                    if (history.Exists) {
                        history.ContentChanged = true;
                    }

                    break;
                }

            case WorkspaceChangeKind.Deleted: {
                    var history = Get(path, existedBefore: true);
                    history.Exists = false;
                    history.Item = null;
                    history.ContentChanged = false;
                    break;
                }

            case WorkspaceChangeKind.Renamed: {
                    ArgumentException.ThrowIfNullOrEmpty(oldPath);
                    string? item = null;
                    var contentChanged = false;
                    // What comes from a temporary file is new, whichever batch heard the file created.
                    if (!TemporaryFileName.IsAt(oldPath)) {
                        var source = Get(oldPath, existedBefore: true);
                        item = source.Exists ? source.Item : null;
                        contentChanged = source.Exists && source.ContentChanged;
                        source.Exists = false;
                        source.Item = null;
                        source.ContentChanged = false;
                    }

                    var target = Get(path, existedBefore: null);
                    target.Exists = true;
                    target.Item = item;
                    target.ContentChanged = contentChanged;
                    break;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not an event a watcher hears.");
        }
    }

    /// <summary>
    /// Says the watch lost track: the batch comes to one <see cref="WorkspaceChangeKind.Rescan"/> of
    /// the watched folder, whatever else it heard.
    /// </summary>
    public void Rescan() => needsRescan = true;

    /// <summary>The changes the batch comes to, which may be none; the batch begins again empty.</summary>
    public IReadOnlyList<WorkspaceChange> Take() {
        List<WorkspaceChange> changes = [];
        if (needsRescan) {
            changes.Add(new WorkspaceChange(WorkspaceChangeKind.Rescan, folder));
        } else {
            // Where each item that was there when the batch began is now.
            Dictionary<string, PathHistory> holders = new(StringComparer.Ordinal);
            foreach (var history in touched) {
                if (history is { Exists: true, Item: not null }) {
                    holders[history.Item] = history;
                }
            }

            foreach (var history in touched) {
                Describe(history, holders.GetValueOrDefault(history.Path), changes);
            }
        }

        histories.Clear();
        touched.Clear();
        needsRescan = false;
        return changes;
    }

    /// <summary>Adds the changes <paramref name="history"/> comes to.</summary>
    /// <param name="history">A path's history.</param>
    /// <param name="holder">
    /// Where the item that was at the path when the batch began is now; null when it is gone, or
    /// nothing was there.
    /// </param>
    /// <param name="changes">The batch's changes so far.</param>
    private static void Describe(PathHistory history, PathHistory? holder, List<WorkspaceChange> changes) {
        if (history.ExistedBefore != true) {
            // An item that came here from elsewhere is told as its rename, from where it was.
            if (history is { Exists: true, Item: null }) {
                changes.Add(
                    new WorkspaceChange(
                        history.ExistedBefore == false ? WorkspaceChangeKind.Created : WorkspaceChangeKind.Changed,
                        history.Path
                    )
                );
            } else if (history is { Exists: false, ExistedBefore: null }) {
                // Something renamed onto it, and then gone, may have replaced what was there.
                changes.Add(new WorkspaceChange(WorkspaceChangeKind.Deleted, history.Path));
            }

            return;
        }

        if (holder == history) {
            if (history.ContentChanged) {
                changes.Add(new WorkspaceChange(WorkspaceChangeKind.Changed, history.Path));
            }

            return;
        }

        if (holder is not null) {
            changes.Add(new WorkspaceChange(WorkspaceChangeKind.Renamed, holder.Path, history.Path));
            if (holder.ContentChanged) {
                changes.Add(new WorkspaceChange(WorkspaceChangeKind.Changed, holder.Path));
            }

            if (history is { Exists: true, Item: null }) {
                changes.Add(new WorkspaceChange(WorkspaceChangeKind.Created, history.Path));
            }

            return;
        }

        // The item that was here is gone. Something new in its place changed the path; an item
        // renamed here from elsewhere is told as that rename.
        if (!history.Exists) {
            changes.Add(new WorkspaceChange(WorkspaceChangeKind.Deleted, history.Path));
        } else if (history.Item is null) {
            changes.Add(new WorkspaceChange(WorkspaceChangeKind.Changed, history.Path));
        }
    }

    private PathHistory Get(string path, bool? existedBefore) {
        if (!histories.TryGetValue(path, out var history)) {
            history = new PathHistory(path, existedBefore);
            histories.Add(path, history);
            touched.Add(history);
        }

        return history;
    }
}
