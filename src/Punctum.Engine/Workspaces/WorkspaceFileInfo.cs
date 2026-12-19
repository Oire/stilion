namespace Oire.Punctum.Engine.Workspaces;

/// <summary>A file or folder, as <see cref="IWorkspace.GetInfoAsync"/> finds it.</summary>
/// <param name="Path">The path asked about, in the workspace's own form.</param>
/// <param name="Kind">What the path names.</param>
/// <param name="Size">
/// The size in bytes of a file, or of a linked file; 0 for a folder, a link to one, or a link whose
/// target is missing.
/// </param>
/// <param name="LastWriteTime">When it was last written, in UTC; a link's target's time when it has one.</param>
public sealed record WorkspaceFileInfo(string Path, WorkspaceEntryKind Kind, long Size, DateTimeOffset LastWriteTime);
