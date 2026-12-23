namespace Oire.Stilion.Engine.Workspaces;

/// <summary>A change on disk a workspace watch reports.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Path">
/// The path it happened to, in the workspace's own form: a renamed item's new path, and for a
/// <see cref="WorkspaceChangeKind.Rescan"/> the watched folder.
/// </param>
/// <param name="OldPath">A renamed item's path before the rename; null for every other change.</param>
public sealed record WorkspaceChange(WorkspaceChangeKind Kind, string Path, string? OldPath = null);
