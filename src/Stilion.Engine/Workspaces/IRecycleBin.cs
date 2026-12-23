namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// The Recycle Bin, which is Windows' alone: the app gives <see cref="LocalWorkspace"/> one, and
/// the Engine itself knows nothing of how it works.
/// </summary>
public interface IRecycleBin {
    /// <summary>
    /// Moves a file or a folder, with everything in it, to the Recycle Bin, with no window or
    /// question of its own. An item the bin can't take (on a drive with no bin, or too large for
    /// it) is left where it is and refused: never deleted for good instead.
    /// </summary>
    /// <param name="path">The full path of the file or folder.</param>
    /// <param name="cancellationToken">Cancels the move before it starts.</param>
    /// <exception cref="WorkspaceException">
    /// The item isn't there (<see cref="WorkspaceError.NotFound"/>), may not be moved
    /// (<see cref="WorkspaceError.AccessDenied"/>), another program has it open
    /// (<see cref="WorkspaceError.InUse"/>), or the bin can't take it or the move failed
    /// otherwise (<see cref="WorkspaceError.Other"/>).
    /// </exception>
    Task RecycleAsync(string path, CancellationToken cancellationToken);
}
