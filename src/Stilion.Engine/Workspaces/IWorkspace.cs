using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// A folder the user works in, and everything the interface does to its folders and files: the
/// interface goes through it even locally, so a remote workspace (Phase 5) slots in. Paths are
/// strings in the workspace's own form, Windows paths locally and Linux paths remotely; the
/// workspace joins and splits them, never the caller.
/// </summary>
/// <remarks>
/// Every failure of a file operation throws a <see cref="WorkspaceException"/> whose
/// <see cref="WorkspaceException.Error"/> says why, the same locally and remotely. A cancelled
/// operation throws <see cref="OperationCanceledException"/>. The operations run off the calling
/// thread, so the GUI thread may await them.
/// </remarks>
public interface IWorkspace: IAsyncDisposable {
    /// <summary>Where the workspace's files are.</summary>
    WorkspaceKind Kind { get; }

    /// <summary>
    /// How the workspace's file system compares paths and names: <see cref="StringComparison.OrdinalIgnoreCase"/>
    /// where it ignores letter case, as Windows' does, and <see cref="StringComparison.Ordinal"/> where
    /// it doesn't, as Linux's. Everything that compares the workspace's paths, its ignore rules among
    /// them, goes by it.
    /// </summary>
    StringComparison PathComparison { get; }

    /// <summary>The name to show for the workspace: the folder's name.</summary>
    string DisplayName { get; }

    /// <summary>The workspace's folder, a full path in the workspace's own form.</summary>
    string Root { get; }

    /// <summary>The path of <paramref name="name"/> in <paramref name="folder"/>.</summary>
    string Combine(string folder, string name);

    /// <summary>The folder <paramref name="path"/> is in; null for the root of a drive or file system.</summary>
    string? GetParent(string path);

    /// <summary>The last part of <paramref name="path"/>: a file's or folder's own name.</summary>
    string GetName(string path);

    /// <summary>
    /// <paramref name="path"/> relative to <see cref="Root"/>, with the workspace's separator;
    /// <c>.</c> for the root itself.
    /// </summary>
    string GetRelativePath(string path);

    /// <summary>
    /// Whether <paramref name="path"/> is inside <paramref name="folder"/>, at any depth. A folder
    /// isn't inside itself. Letter case counts as the workspace's file system counts it.
    /// </summary>
    bool IsUnder(string path, string folder);

    /// <summary>Reads a whole file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <param name="progress">
    /// Told, on whatever thread reads, how many bytes have come so far, several times for a large file; null to tell
    /// nobody. A workspace that can't know says nothing, and whoever shows it then has no percentage to show.
    /// </param>
    Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken, IProgress<long>? progress = null);

    /// <summary>
    /// Writes a whole file, creating it when it isn't there, so that it holds either its old content
    /// or <paramref name="content"/>, never part of it: through a temporary file in the same folder,
    /// renamed over the original. A file that is there keeps its attributes and permissions, and a
    /// symbolic link stays a link, its target written. A read-only file isn't written
    /// (<see cref="WorkspaceError.AccessDenied"/>).
    /// </summary>
    Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>
    /// What <paramref name="path"/> names; null only when nothing is there. What can't be looked at, as in a folder that
    /// denies access or on a share that doesn't answer, throws, so no file is ever taken for deleted because of it.
    /// </summary>
    Task<WorkspaceFileInfo?> GetInfoAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// The files and folders in <paramref name="folder"/>, hidden ones included, in no particular
    /// order; not those in its subfolders.
    /// </summary>
    Task<IReadOnlyList<WorkspaceEntry>> ListAsync(string folder, CancellationToken cancellationToken);

    /// <summary>
    /// Creates an empty file. Its folder must be there; a file or folder with its name must not
    /// (<see cref="WorkspaceError.AlreadyExists"/>).
    /// </summary>
    Task CreateFileAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Creates a folder. The folder it goes in must be there; a file or folder with its name must
    /// not (<see cref="WorkspaceError.AlreadyExists"/>).
    /// </summary>
    Task CreateDirectoryAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Renames or moves a file or folder to <paramref name="newPath"/>, where nothing may be
    /// (<see cref="WorkspaceError.AlreadyExists"/>), except the same item with its name in another
    /// letter case where the file system ignores case.
    /// </summary>
    Task RenameAsync(string path, string newPath, CancellationToken cancellationToken);

    /// <summary>Deletes a file or folder, as <paramref name="mode"/> says.</summary>
    Task DeleteAsync(string path, DeleteMode mode, CancellationToken cancellationToken);

    /// <summary>
    /// Watches <paramref name="folder"/> for changes, until the watch is disposed: everything under it
    /// when <paramref name="includeSubfolders"/> is true, its own entries alone (its files, and its
    /// subfolders as items, not what they hold) when false. The folder must be there
    /// (<see cref="WorkspaceError.NotFound"/>) and be a folder.
    /// </summary>
    IWorkspaceWatch Watch(string folder, bool includeSubfolders);

    /// <summary>
    /// Searches the workspace's files, as they are on its disk, but for those <c>.gitignore</c> and
    /// <paramref name="excludes"/> hide, those too large to open (<see cref="FileLimit.MaximumMegabytes"/>), and
    /// <c>.git</c>. Canceling, or leaving the batches before their end, stops the search. Without ripgrep on the workspace's machine it fails
    /// (<see cref="WorkspaceError.ToolMissing"/>).
    /// </summary>
    /// <param name="query">What to search for; its text isn't empty.</param>
    /// <param name="excludes">
    /// The exclude settings, git patterns relative to <see cref="Root"/>. One that isn't a pattern is
    /// ignored, as <see cref="Ignoring.IgnoreRules"/> does.
    /// </param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>
    /// The matches as they're found, the files' paths relative to <see cref="Root"/>, then the
    /// summary, in the last batch.
    /// </returns>
    /// <exception cref="SearchException">
    /// The query's regular expression, or one of its file patterns, is wrong.
    /// </exception>
    IAsyncEnumerable<SearchBatch> SearchAsync(
        SearchQuery query,
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Lists the files <see cref="SearchAsync"/> looks into, with the same <paramref name="excludes"/>,
    /// and those too large for it, at any depth and in no particular order. Canceling, or leaving the batches before their end,
    /// stops it. Without ripgrep on the workspace's machine it fails
    /// (<see cref="WorkspaceError.ToolMissing"/>).
    /// </summary>
    /// <param name="excludes">The exclude settings, as for <see cref="SearchAsync"/>.</param>
    /// <param name="cancellationToken">Stops the listing.</param>
    /// <returns>The files' paths as they're found, relative to <see cref="Root"/>.</returns>
    IAsyncEnumerable<IReadOnlyList<string>> ListFilesAsync(
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    );
}
