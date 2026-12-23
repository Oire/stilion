namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// A workspace operation failed. <see cref="Error"/> says why, in terms the interface can act on,
/// and <see cref="Path"/> says on what. The message is for the log, in English: the interface
/// builds what the user hears from <see cref="Error"/> and <see cref="Path"/>.
/// </summary>
public sealed class WorkspaceException: Exception {
    /// <summary>Creates the exception.</summary>
    /// <param name="error">Why the operation failed.</param>
    /// <param name="path">The path it failed on, in the workspace's own form.</param>
    /// <param name="message">What happened, for the log.</param>
    /// <param name="innerException">The exception the operation failed with, if any.</param>
    public WorkspaceException(WorkspaceError error, string path, string message, Exception? innerException = null)
        : base(message, innerException) {
        Error = error;
        Path = path;
    }

    /// <summary>Why the operation failed.</summary>
    public WorkspaceError Error { get; }

    /// <summary>The path the operation failed on, in the workspace's own form.</summary>
    public string Path { get; }
}
