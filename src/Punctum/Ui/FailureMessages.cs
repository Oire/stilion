using Oire.Punctum.Engine.Workspaces;
using static WxKit.Gettext;

namespace Oire.Punctum.Ui;

/// <summary>
/// What the user is told, in one sentence, when a file or folder couldn't be changed: the messages
/// the explorer and the documents share, built from a <see cref="WorkspaceError"/> and the item's name.
/// </summary>
internal static class FailureMessages {
    /// <summary>
    /// Another program holds the file named <paramref name="name"/> (<see cref="WorkspaceError.InUse"/>):
    /// the same sentence for a save, a rename, a delete and a reload.
    /// </summary>
    public static string InUse(string name) =>
        _("{0} is open in another program. Close it there and try again.", name);

    /// <summary>What the user is told when <paramref name="name"/> couldn't be renamed, for <paramref name="error"/>.</summary>
    public static string Rename(string name, WorkspaceError error) => error switch {
        WorkspaceError.NotFound => _("{0} isn't there anymore.", name),
        WorkspaceError.AccessDenied => _("You don't have permission to rename {0}.", name),
        WorkspaceError.InUse => InUse(name),
        _ => _("Punctum couldn't rename {0}. The log has the details.", name),
    };

    /// <summary>
    /// What the user is told when <paramref name="name"/> couldn't go to the Recycle Bin, for
    /// <paramref name="error"/>.
    /// </summary>
    public static string Delete(string name, WorkspaceError error) => error switch {
        WorkspaceError.NotFound => _("{0} isn't there anymore.", name),
        WorkspaceError.AccessDenied => _("You don't have permission to delete {0}.", name),
        WorkspaceError.InUse => InUse(name),
        _ => _("Punctum couldn't move {0} to the Recycle Bin. The log has the details.", name),
    };

    /// <summary>
    /// What the user is told when <paramref name="name"/> couldn't be created in the folder named
    /// <paramref name="folder"/>, for <paramref name="error"/>.
    /// </summary>
    public static string Create(string name, string folder, WorkspaceError error) => error switch {
        WorkspaceError.AlreadyExists => Taken(name, folder),
        WorkspaceError.NotFound => _("{0} isn't there anymore.", folder),
        WorkspaceError.AccessDenied => _("You don't have permission to create {0} in {1}.", name, folder),
        _ => _("Punctum couldn't create {0}. The log has the details.", name),
    };

    /// <summary>The folder named <paramref name="folder"/> has something named <paramref name="name"/> already.</summary>
    public static string Taken(string name, string folder) =>
        _("There's already an item named {0} in {1}. Choose another name.", name, folder);
}
