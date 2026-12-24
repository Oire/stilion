namespace Oire.Stilion.Services.Session;

/// <summary>One main window of the session (<see cref="SessionState"/>).</summary>
internal sealed record WindowState {
    /// <summary>The folder open in its explorer; null when none was.</summary>
    public string? Folder { get; set; }

    /// <summary>
    /// Where the window was and how big, and whether it was maximized, as WxKit's
    /// <c>WindowGeometry</c> writes it (<c>TopLevelWindow.SaveGeometry</c>); null when wxWidgets couldn't
    /// tell.
    /// </summary>
    public string? Geometry { get; set; }

    /// <summary>Whether its explorer, the side bar, was shown.</summary>
    public bool ExplorerVisible { get; set; }

    /// <summary>
    /// The side bar's width, shown or hidden, in device-independent pixels; null while it was never
    /// shown or given one.
    /// </summary>
    public int? ExplorerWidth { get; set; }

    /// <summary>Whether its bottom pane, the panel, was shown.</summary>
    public bool BottomPaneVisible { get; set; }

    /// <summary>
    /// The bottom pane's height, shown or hidden, in device-independent pixels; null while it was never
    /// shown or given one.
    /// </summary>
    public int? BottomPaneHeight { get; set; }

    /// <summary>
    /// The name of the bottom pane's current page (<see cref="Ui.Panes.BottomPanePage.Name"/>); null
    /// while it had none.
    /// </summary>
    public string? BottomPanePage { get; set; }

    /// <summary>What the fields of its search page held; null in a session from before there was one.</summary>
    public SearchState? Search { get; set; }

    /// <summary>Its tabs, in their order.</summary>
    public IReadOnlyList<TabState> Tabs { get; set; } = [];

    /// <summary>The index of the tab that was current, in <see cref="Tabs"/>; -1 with no tab open.</summary>
    public int ActiveTab { get; set; } = -1;

    /// <summary>
    /// The tabs' indexes in <see cref="Tabs"/>, the one used last first, which Ctrl+Tab follows in
    /// most-recently-used order.
    /// </summary>
    public IReadOnlyList<int> RecentlyUsed { get; set; } = [];
}
