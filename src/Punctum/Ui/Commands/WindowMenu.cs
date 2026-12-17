using WxKit;

namespace Oire.Punctum.Ui.Commands;

/// <summary>
/// Keeps the Window menu listing the open documents, after the catalog's commands, in the order of
/// their tabs: each item the document's name, with <c>*</c> before it when it's modified, the
/// current one checked, and the first nine on Alt+1 to Alt+9. Choosing one switches to it.
/// </summary>
/// <remarks>
/// <para>
/// WxKit's menus can't take an item away, so when the number of documents changes, the menu is built
/// again and put in place of the old one (<see cref="MenuBar.Replace"/>), which also gives wxWidgets'
/// accelerators the new items' shortcuts; when it doesn't, the items' labels and checks change in place.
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
    private readonly CommandCatalog catalog;
    private readonly EditorTabs tabs;
    private readonly List<MenuItem> fileItems = [];

    /// <summary>Lists the documents of <paramref name="tabs"/> on <paramref name="frame"/>'s Window menu, and keeps it so.</summary>
    /// <param name="frame">The frame, its menu bar built from <paramref name="catalog"/> (<see cref="MenuBuilder"/>).</param>
    /// <param name="catalog">The commands, which come first on the menu.</param>
    /// <param name="tabs">The open documents.</param>
    public WindowMenu(Frame frame, CommandCatalog catalog, EditorTabs tabs) {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(tabs);

        this.frame = frame;
        this.catalog = catalog;
        this.tabs = tabs;
        tabs.PagesChanged += (_, _) => Refresh();
        tabs.CurrentChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>The Window menu as it is now.</summary>
    internal Menu? Menu => Position is { } position ? frame.MenuBar?.GetMenu(position) : null;

    /// <summary>The documents' items, in the order of their tabs.</summary>
    internal IReadOnlyList<MenuItem> FileItems => fileItems;

    /// <summary>Where the Window menu is on the menu bar, or null when the bar has none.</summary>
    private int? Position {
        get {
            if (frame.MenuBar is not { } bar) {
                return null;
            }

            var title = MenuBuilder.TitleOf(CommandMenu.Window);
            for (var position = 0; position < bar.MenuCount; position++) {
                if (String.Equals(bar.GetMenuLabel(position), title, StringComparison.Ordinal)) {
                    return position;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// The item's text for the document at <paramref name="index"/>, from 0, shown as
    /// <paramref name="label"/>: its number as its mnemonic and Alt with it as its shortcut for the
    /// first nine, 0 as the tenth's mnemonic, and the label alone after that.
    /// </summary>
    internal static string ItemText(int index, string label) {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(label);

        // An ampersand in a file's name stands for itself.
        var shown = label.Replace("&", "&&", StringComparison.Ordinal);
        return index switch {
            < ShortcutCount => $"&{index + 1} {shown}\t{ShortcutOf(index)}",
            ShortcutCount => $"1&0 {shown}",
            _ => shown,
        };
    }

    /// <summary>The shortcut of the document at <paramref name="index"/>, from 0: Alt+1 to Alt+9.</summary>
    internal static string ShortcutOf(int index) => $"Alt+{index + 1}";

    /// <summary>Lists the documents again, as they are now.</summary>
    internal void Refresh() {
        if (Position is not { } position) {
            return;
        }

        var pages = tabs.Pages;
        if (fileItems.Count != pages.Count) {
            Rebuild(position, pages);
            return;
        }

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

    /// <summary>Builds the menu again, the catalog's commands then the documents, in place of the one at <paramref name="position"/>.</summary>
    private void Rebuild(int position, IReadOnlyList<EditorPage> pages) {
        // The menu is on the bar, so the catalog has commands for it.
        var menu = MenuBuilder.BuildMenu(catalog, CommandMenu.Window)
            ?? throw new InvalidOperationException("The catalog has no command for the Window menu.");
        fileItems.Clear();
        if (pages.Count > 0) {
            menu.AppendSeparator();
        }

        for (var i = 0; i < pages.Count; i++) {
            var item = menu.Append(FirstFileId + i, ItemText(i, EditorTabs.LabelOf(pages[i])), kind: MenuItemKind.Check);
            item.IsChecked = ReferenceEquals(pages[i], tabs.Current);
            var index = i;
            item.Click += (_, _) => Choose(index);
            fileItems.Add(item);
        }

        frame.MenuBar!.Replace(position, menu, MenuBuilder.TitleOf(CommandMenu.Window))?.Dispose();
    }

    /// <summary>Switches to the document at <paramref name="index"/>, if it's still open.</summary>
    private void Choose(int index) {
        if (index < tabs.Count) {
            tabs.Select(tabs.Pages[index]);
        }
    }
}
