namespace Oire.Punctum.Engine.Workspaces;

/// <summary>A batch of changes a workspace watch reports at once.</summary>
/// <param name="changes">The changes, never empty.</param>
public sealed class WorkspaceChangesEventArgs(IReadOnlyList<WorkspaceChange> changes): EventArgs {
    /// <summary>
    /// The changes, at most one for each path and none that undo each other, in the order their
    /// paths were first touched.
    /// </summary>
    public IReadOnlyList<WorkspaceChange> Changes { get; } = changes;
}
