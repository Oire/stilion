using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Tools;
using Oire.Stilion.Utils.Constants;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>
/// What the user is told, in one sentence, when a file or folder couldn't be changed: the messages
/// the explorer and the documents share, built from a <see cref="WorkspaceError"/> and the item's name,
/// why one of the app's own files couldn't be (<see cref="Reason"/>), that the clipboard is in use, why the open
/// folder couldn't be searched, and that ripgrep is missing or couldn't be downloaded.
/// </summary>
internal static class FailureMessages {
    /// <summary>
    /// Another program holds the file named <paramref name="name"/> (<see cref="WorkspaceError.InUse"/>):
    /// the same sentence for a save, a rename, a delete and a reload.
    /// </summary>
    public static string InUse(string name) =>
        // TRANSLATORS: {0} is the name of a file or a folder.
        _("{0} is open in another program. Close it there and try again.", name);

    /// <summary>
    /// Another program has the clipboard open, so nothing was cut, copied or pasted: the same sentence for each.
    /// </summary>
    public static string ClipboardInUse => _("Another program is using the clipboard. Try again.");

    /// <summary>
    /// ripgrep isn't there to search or list a folder's files (<see cref="WorkspaceError.ToolMissing"/>).
    /// </summary>
    // TRANSLATORS: ripgrep is the name of the program that searches the files.
    public static string RipgrepMissing => _("Search needs ripgrep, which wasn't found.");

    /// <summary>
    /// What the user is told when the files of the open folder, <paramref name="folder"/>, couldn't be searched, for
    /// <paramref name="error"/>; <see cref="RipgrepMissing"/> is for <see cref="WorkspaceError.ToolMissing"/>.
    /// </summary>
    public static string Search(string folder, WorkspaceError error) => error switch {
        // TRANSLATORS: {0} is the folder's path.
        WorkspaceError.NotFound => _("The folder {0} isn't there anymore.", folder),
        // TRANSLATORS: {0} is the folder's path.
        WorkspaceError.AccessDenied => _("You don't have permission to search {0}.", folder),
        // TRANSLATORS: {0} is the folder's path.
        _ => _("Stilion couldn't search {0}. The log has the details.", folder),
    };

    /// <summary>What the user is told when ripgrep couldn't be downloaded, for <paramref name="error"/>.</summary>
    public static string DownloadRipgrep(ToolDownloadError error) => error switch {
        // TRANSLATORS: ripgrep is the name of the program that searches the files.
        ToolDownloadError.Connection => _("Stilion couldn't download ripgrep, because the connection to the server failed."),
        // TRANSLATORS: ripgrep is the name of the program that searches the files.
        ToolDownloadError.WrongFile => _("The file downloaded for ripgrep isn't the right one, so Stilion deleted it."),
        // TRANSLATORS: ripgrep is the name of the program that searches the files.
        ToolDownloadError.Disk => _("Stilion couldn't save ripgrep on the disk."),
        // TRANSLATORS: ripgrep is the name of the program that searches the files.
        _ => _("Stilion couldn't download ripgrep. The log has the details."),
    };

    /// <summary>What the user is told when <paramref name="name"/> couldn't be renamed, for <paramref name="error"/>.</summary>
    public static string Rename(string name, WorkspaceError error) => error switch {
        // TRANSLATORS: {0} is the name of a file or a folder.
        WorkspaceError.NotFound => _("{0} isn't there anymore.", name),
        // TRANSLATORS: {0} is the name of a file or a folder.
        WorkspaceError.AccessDenied => _("You don't have permission to rename {0}.", name),
        WorkspaceError.InUse => InUse(name),
        // TRANSLATORS: {0} is the name of a file or a folder.
        _ => _("Stilion couldn't rename {0}. The log has the details.", name),
    };

    /// <summary>
    /// What the user is told when <paramref name="name"/> couldn't go to the Recycle Bin, for
    /// <paramref name="error"/>.
    /// </summary>
    public static string Delete(string name, WorkspaceError error) => error switch {
        // TRANSLATORS: {0} is the name of a file or a folder.
        WorkspaceError.NotFound => _("{0} isn't there anymore.", name),
        // TRANSLATORS: {0} is the name of a file or a folder.
        WorkspaceError.AccessDenied => _("You don't have permission to delete {0}.", name),
        WorkspaceError.InUse => InUse(name),
        // TRANSLATORS: {0} is the name of a file or a folder.
        _ => _("Stilion couldn't move {0} to the Recycle Bin. The log has the details.", name),
    };

    /// <summary>
    /// What the user is told when <paramref name="name"/> couldn't be created in the folder named
    /// <paramref name="folder"/>, for <paramref name="error"/>.
    /// </summary>
    public static string Create(string name, string folder, WorkspaceError error) => error switch {
        WorkspaceError.AlreadyExists => Taken(name, folder),
        WorkspaceError.NotFound => _("{0} isn't there anymore.", folder),
        // TRANSLATORS: {0} is the name of the new file or folder, {1} of the folder it was to be in.
        WorkspaceError.AccessDenied => _("You don't have permission to create {0} in {1}.", name, folder),
        // TRANSLATORS: {0} is the name of the new file or folder.
        _ => _("Stilion couldn't create {0}. The log has the details.", name),
    };

    /// <summary>The folder named <paramref name="folder"/> has something named <paramref name="name"/> already.</summary>
    public static string Taken(string name, string folder) =>
        // TRANSLATORS: {0} is the name of a file or a folder, {1} of the folder it's in.
        _("There's already an item named {0} in {1}. Choose another name.", name, folder);

    /// <summary>
    /// Why <paramref name="error"/> stopped something done outside a workspace, such as importing a theme:
    /// the sentence after the one that says what couldn't be done. Never the exception's own message, which
    /// .NET writes in English whatever the interface language; the caller logs it.
    /// </summary>
    public static string Reason(Exception error) => error switch {
        // TRANSLATORS: Said after a sentence that says what Stilion couldn't do.
        UnauthorizedAccessException => _("You don't have permission."),
        // TRANSLATORS: Said after a sentence that says what Stilion couldn't do.
        FileNotFoundException or DirectoryNotFoundException => _("The file or folder isn't there anymore."),
        IOException { HResult: HResult.SharingViolation or HResult.LockViolation } =>
            // TRANSLATORS: Said after a sentence that says what Stilion couldn't do.
            _("Another program has the file open. Close it there and try again."),
        // TRANSLATORS: Said after a sentence that says what Stilion couldn't do.
        _ => _("The log has the details."),
    };
}
