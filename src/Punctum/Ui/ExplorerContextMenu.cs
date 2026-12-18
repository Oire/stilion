using Oire.Punctum.Ui.Commands;
using Oire.Punctum.Ui.Panes;
using WxKit;

namespace Oire.Punctum.Ui;

/// <summary>
/// The explorer's context menu: New File and New Folder, then Reveal in File Explorer, then Copy Path
/// and Copy Relative Path, then Rename and Delete, each running its command from the window's
/// <see cref="CommandCatalog"/> (those of <see cref="CommandMenu.Explorer"/>), on the selected item.
/// </summary>
/// <remarks>
/// <para>
/// It opens on the tree's item menu event, which wxWidgets raises for a right click on an item, which
/// selects it first, and for Shift+F10 and the Applications key, for the selected item: from the
/// mouse where the click was, from the keyboard below the item's label.
/// </para>
/// <para>
/// Its items are enabled as their commands can be done when it opens, and show their shortcuts, F2
/// and Delete, which the tree itself takes. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class ExplorerContextMenu {
    private readonly ExplorerPane pane;
    private readonly CommandCatalog catalog;

    /// <summary>Gives <paramref name="pane"/>'s tree its context menu, of <paramref name="catalog"/>'s explorer commands.</summary>
    public ExplorerContextMenu(ExplorerPane pane, CommandCatalog catalog) {
        ArgumentNullException.ThrowIfNull(pane);
        ArgumentNullException.ThrowIfNull(catalog);

        this.pane = pane;
        this.catalog = catalog;
        pane.Tree.ItemContextMenu += OnItemContextMenu;
    }

    /// <summary>How many times the menu has opened, for tests.</summary>
    internal int TimesShown { get; private set; }

    /// <summary>
    /// The menu as it would open now: an item for each explorer command of the catalog, in its groups,
    /// enabled when the command can be done, each running its command through the catalog. The caller
    /// disposes it.
    /// </summary>
    internal Menu Build() {
        var menu = MenuBuilder.BuildMenu(catalog, CommandMenu.Explorer) ?? new Menu();
        foreach (var item in menu.Items) {
            if (!item.IsSeparator && catalog.Find(item.Id) is { } command) {
                item.IsEnabled = command.CanRun;
            }
        }

        return menu;
    }

    /// <summary>
    /// Opens the menu for the event's item, selected first, where the click was, or below the item's
    /// label from the keyboard, and takes the event.
    /// </summary>
    private void OnItemContextMenu(object? sender, TreeEventArgs e) {
        if (e.Item is not { } item) {
            return;
        }

        var tree = pane.Tree;
        // A right click selects the item it's on, as File Explorer does; the keyboard's is the selected one.
        if (tree.Selection != item) {
            tree.SelectItem(item);
        }

        var position = e.Position;
        if (position == Point.Default && tree.TryGetBoundingRect(item, out var label, true)) {
            position = new Point(label.X, label.Y + label.Height);
        }

        using var menu = Build();
        TimesShown++;
        // Modal: the item chosen runs its command before it returns.
        tree.PopupMenu(menu, position);
    }
}
