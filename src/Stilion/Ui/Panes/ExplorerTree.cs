using WxKit;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// The explorer's tree control: a <see cref="TreeCtrl"/> whose <see cref="TreeCtrl.SortChildren"/>
/// orders a folder's items as the explorer shows them (<see cref="ExplorerNode.Compare"/>), folders
/// first, then files, by name. Sorting moves the items themselves, so a folder keeps its loaded
/// children and its expansion, and the selection stays on its item.
/// </summary>
internal sealed class ExplorerTree: TreeCtrl {
    /// <summary>Creates the tree in <paramref name="parent"/> with <paramref name="style"/>.</summary>
    public ExplorerTree(Window parent, TreeCtrlStyle style) : base(parent, style: style) { }

    /// <inheritdoc/>
    protected override int OnCompareItems(TreeItemId item1, TreeItemId item2) =>
        ExplorerNode.Compare(GetItemData(item1) as ExplorerNode, GetItemData(item2) as ExplorerNode);
}
