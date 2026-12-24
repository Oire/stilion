namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// The menu a command's item is on: a menu of the menu bar, in the order the menus come, or the
/// explorer's context menu.
/// </summary>
internal enum CommandMenu {
    /// <summary>File.</summary>
    File,

    /// <summary>Edit.</summary>
    Edit,

    /// <summary>View.</summary>
    View,

    /// <summary>Go.</summary>
    Go,

    /// <summary>Window.</summary>
    Window,

    /// <summary>Help.</summary>
    Help,

    /// <summary>
    /// The explorer's context menu (<see cref="ExplorerContextMenu"/>), on no menu of the bar: its
    /// commands act on the explorer's selected item, and their shortcuts, F2 and Delete, are the
    /// tree's own, which the editor keeps for itself.
    /// </summary>
    Explorer,
}
