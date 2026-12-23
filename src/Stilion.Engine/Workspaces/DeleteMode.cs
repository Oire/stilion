namespace Oire.Stilion.Engine.Workspaces;

/// <summary>How <see cref="IWorkspace.DeleteAsync"/> deletes.</summary>
public enum DeleteMode {
    /// <summary>
    /// To the Recycle Bin, so the user can bring it back. A workspace with no bin refuses it
    /// (<see cref="WorkspaceError.Other"/>), and so does a bin that can't take the item: it is
    /// never deleted for good instead.
    /// </summary>
    RecycleBin,

    /// <summary>For good. A folder goes with everything in it; a symbolic link goes, not its target.</summary>
    Permanent,
}
