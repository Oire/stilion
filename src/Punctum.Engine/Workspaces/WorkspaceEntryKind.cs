namespace Oire.Punctum.Engine.Workspaces;

/// <summary>What a path in a workspace names.</summary>
public enum WorkspaceEntryKind {
    /// <summary>A file.</summary>
    File,

    /// <summary>A folder.</summary>
    Folder,

    /// <summary>A symbolic link to a file, or a link whose target is missing.</summary>
    SymlinkToFile,

    /// <summary>A symbolic link to a folder.</summary>
    SymlinkToFolder,
}
