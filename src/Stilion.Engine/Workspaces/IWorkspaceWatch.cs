namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// A watch of a folder, and everything under it or its own entries alone, from
/// <see cref="IWorkspace.Watch"/>. Changes come in batches: what happens close together arrives
/// together, each path once, with what undid itself left out (a temporary file created and renamed
/// away). Disposing stops the watch.
/// </summary>
/// <remarks>
/// <see cref="Changed"/> is raised on a thread pool thread, one batch at a time, in order; a handler
/// that touches the interface posts to the GUI thread. The watch doesn't tell the app's own changes
/// from others': a save arrives as a change to the file saved, never as the temporary file it went through.
/// </remarks>
public interface IWorkspaceWatch: IDisposable {
    /// <summary>The folder watched, a full path in the workspace's own form.</summary>
    string Folder { get; }

    /// <summary>
    /// Whether the watch covers everything under <see cref="Folder"/>; when false, only its own
    /// entries: a change inside a subfolder isn't reported, though the subfolder itself created,
    /// renamed or deleted is, and an item moved in from elsewhere is created, one moved out deleted.
    /// </summary>
    bool IncludesSubfolders { get; }

    /// <summary>
    /// Raised with each batch of changes. None is raised once <see cref="IDisposable.Dispose"/> has
    /// returned, though a batch being raised as it is called may still finish.
    /// </summary>
    event EventHandler<WorkspaceChangesEventArgs>? Changed;
}
