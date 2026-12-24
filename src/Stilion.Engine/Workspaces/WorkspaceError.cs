namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// Why a workspace operation failed, the same locally and remotely, so the interface reacts to it
/// the same way.
/// </summary>
public enum WorkspaceError {
    /// <summary>The file or folder isn't there, or the folder it would go in isn't.</summary>
    NotFound,

    /// <summary>The user may not read or change it, or it is read-only.</summary>
    AccessDenied,

    /// <summary>A file or folder with that name is already there.</summary>
    AlreadyExists,

    /// <summary>The workspace's connection is down (remote workspaces, Phases 5 and 6).</summary>
    NotConnected,

    /// <summary>
    /// Another program has the file or folder open and won't share it (a sharing or lock violation
    /// on Windows), still after the workspace waited for it, where it does: closing it there and
    /// trying again works.
    /// </summary>
    InUse,

    /// <summary>
    /// A program the operation needs isn't on the workspace's machine: ripgrep, for a search or a list of the files.
    /// </summary>
    ToolMissing,

    /// <summary>Anything else; the exception's message and inner exception say what.</summary>
    Other,
}
