namespace Oire.Punctum.Engine.Workspaces;

/// <summary>A file or folder in a folder, as <see cref="IWorkspace.ListAsync"/> lists it.</summary>
/// <param name="Name">The entry's name, without its folder.</param>
/// <param name="Path">The entry's full path, in the workspace's own form.</param>
/// <param name="Kind">What the entry is.</param>
/// <param name="Size">
/// The size in bytes of a file, or of a linked file; 0 for a folder, a link to one, or a link whose
/// target is missing.
/// </param>
/// <param name="LastWriteTime">When it was last written, in UTC; a link's target's time when it has one.</param>
public sealed record WorkspaceEntry(
    string Name,
    string Path,
    WorkspaceEntryKind Kind,
    long Size,
    DateTimeOffset LastWriteTime
);
