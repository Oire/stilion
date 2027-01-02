namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>What an item's check box shows in a tree with Windows' own boxes, as <see cref="WxKit.TreeCtrl.SetItemState"/> takes it.</summary>
internal enum TreeCheckState {
    /// <summary>It isn't checked.</summary>
    Unchecked = 0,

    /// <summary>It's checked.</summary>
    Checked = 1,

    /// <summary>Some of what is under it is checked, and some isn't.</summary>
    Partly = 2,
}
