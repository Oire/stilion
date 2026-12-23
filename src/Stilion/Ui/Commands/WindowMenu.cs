using WxKit;

namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// Keeps the Window menu listing the open documents, after the catalog's commands, in the order of
/// their tabs: each item the document's name, with <c>*</c> before it when it's modified, the
/// current one checked, and the first nine on Alt+1 to Alt+9. Choosing one switches to it.
/// </summary>
/// <remarks>
/// <para>
/// When the number of documents changes, items are added at the end of the menu or taken off it, with
/// their shortcuts; the other items' labels and checks change in place, so the menu, and the catalog's
/// commands on it, are never built again.
/// </para>
/// <para>
/// Alt and a digit opens no menu, since every menu's mnemonic is a letter, so no mnemonic is lost;
/// the catalog keeps Alt+1 to Alt+9 for these items (<see cref="CommandCatalog"/>). Each item's
/// mnemonic is its number, 1 to 9, and 0 for the tenth; the items after it have none.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class WindowMenu {
    /// <summary>
    /// The id of the first document's item, the next ones following: above every
    /// <see cref="CommandId"/>, and below 32768, the most a Windows menu item's id can be.
    /// </summary>
    internal const int FirstFileId = 7001;

    /// <summary>How many documents get a shortcut, Alt+1 to Alt+9.</summary>
    internal const int ShortcutCount = 9;

    private readonly Frame frame;
    private readonly EditorTabs tabs;
    private readonly List<MenuItem> fileItems = [];

    /// <summary>The line between the catalog's commands and the documents, while any is open.</summary>
    private MenuItem? separator;

    /// <summary>Lists the documents of <paramref name="tabs"/> on <paramref name="frame"/>'s Window menu, and keeps it so.</summary>
    /// <param name="frame">
    /// The frame, its menu bar built from the command catalog (<see cref="MenuBuilder"/>), whose commands
    /// come first on the menu.
    /// </param>
    /// <param name="tabs">The open documents.</param>
    public WindowMenu(Frame frame, EditorTabs tabs) {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(tabs);

        this.frame = frame;
        this.tabs = tabs;
        tabs.PagesChanged += (_, _) => Refresh();
        tabs.CurrentChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>The Window menu as it is now.</summary>
    internal Menu? Menu => MenuBuilder.PositionOf(frame, CommandMenu.Window) is { } position
        ? frame.MenuBar?.Menus[position]
        : null;

    /// <summary>The documents' items, in the order of their tabs.</summary>
    internal IReadOnlyList<MenuItem> FileItems => fileItems;

    /// <summary>
    /// The item's text for the document at <paramref name="index"/>, from 0, shown as
    /// <paramref name="label"/>: its number as its mnemonic and Alt with it as its shortcut for the
    /// first nine, 0 as the tenth's mnemonic, and the label alone after that.
    /// </summary>
    internal static string ItemText(int index, string label) {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(label);

        return MenuText.Numbered(index, label, index < ShortcutCount ? KeyNames.Show(ShortcutOf(index)) : null);
    }

    /// <summary>The shortcut of the document at <paramref name="index"/>, from 0: Alt+1 to Alt+9.</summary>
    internal static string ShortcutOf(int index) => $"Alt+{index + 1}";

    /// <summary>Lists the documents again, as they are now.</summary>
    internal void Refresh() {
        if (Menu is not { } menu) {
            return;
        }

        var pages = tabs.Pages;
        MatchCount(menu, pages);
        for (var i = 0; i < pages.Count; i++) {
            var item = fileItems[i];
            var text = ItemText(i, EditorTabs.LabelOf(pages[i]));
            if (!String.Equals(item.Label, text, StringComparison.Ordinal)) {
                item.Label = text;
            }

            var isCurrent = ReferenceEquals(pages[i], tabs.Current);
            if (item.IsChecked != isCurrent) {
                item.IsChecked = isCurrent;
            }
        }
    }

    /// <summary>
    /// Adds items to <paramref name="menu"/>, or takes the last ones off it, until it has one for each of
    /// <paramref name="pages"/>, with a separator before the first.
    /// </summary>
    private void MatchCount(Menu menu, IReadOnlyList<EditorPage> pages) {
        while (fileItems.Count > pages.Count) {
            menu.Delete(fileItems[^1]);
            fileItems.RemoveAt(fileItems.Count - 1);
        }

        if (pages.Count == 0 && separator is not null) {
            menu.Delete(separator);
            separator = null;
        } else if (pages.Count > 0) {
            separator ??= menu.AppendSeparator();
        }

        while (fileItems.Count < pages.Count) {
            var index = fileItems.Count;
            var item = menu.Append(
                FirstFileId + index,
                ItemText(index, EditorTabs.LabelOf(pages[index])),
                kind: MenuItemKind.Check
            );
            item.Click += (_, _) => Choose(index);
            fileItems.Add(item);
        }
    }

    /// <summary>Switches to the document at <paramref name="index"/>, if it's still open.</summary>
    private void Choose(int index) {
        if (index < tabs.Count) {
            tabs.Select(tabs.Pages[index]);
        }
    }
}
