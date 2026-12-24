using Oire.Stilion.Utils;
using WxKit;

namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// One command of the <see cref="CommandCatalog"/>: what its menu item says and where it goes, its
/// shortcut, what it does, and whether it can be done now. Menus are built from these
/// (<see cref="MenuBuilder"/>), and the command palette lists them (<see cref="Dialogs.CommandPaletteDialog"/>).
/// </summary>
internal sealed record AppCommand {
    /// <summary>The command's id, which its menu item sends.</summary>
    public required CommandId Id { get; init; }

    /// <summary>The menu its item is on.</summary>
    public required CommandMenu Menu { get; init; }

    /// <summary>
    /// The group of items it belongs to on its menu: the items go in the order of their groups,
    /// then in the order they were added, with a separator between one group and the next.
    /// </summary>
    public required int Group { get; init; }

    /// <summary>
    /// The submenu its item is on, inside <see cref="Menu"/>: the submenu's label, translated, with an
    /// ampersand before its mnemonic, such as "Line &amp;Endings"; null for an item on the menu
    /// itself. The commands with the same submenu share it, which goes where the first of them would,
    /// and the command palette names it. Set it too for an item that another class puts in a submenu
    /// (<see cref="HasMenuItem"/>).
    /// </summary>
    public string? Submenu { get; init; }

    /// <summary>
    /// Whether <see cref="MenuBuilder"/> gives the command its item on <see cref="Menu"/>; false for
    /// one whose item a class of its own puts in place among items that aren't commands, as
    /// <see cref="ThemeMenu"/> puts View, Theme's among the themes.
    /// </summary>
    public bool HasMenuItem { get; init; } = true;

    /// <summary>What kind of item it is: a plain one, or a radio item checked as <see cref="IsChecked"/> says.</summary>
    public MenuItemKind Kind { get; init; } = MenuItemKind.Normal;

    /// <summary>Whether its check or radio item is checked now, read as its menu opens; null for a plain item.</summary>
    public Func<bool>? IsChecked { get; init; }

    /// <summary>
    /// The item's text, translated, with an ampersand before its mnemonic, such as "&amp;Open...";
    /// without its shortcut.
    /// </summary>
    public required string Label { get; init; }

    /// <summary>
    /// The shortcut, in English, such as "Ctrl+O" or "Alt+F4"; null for none. The menu item shows it after
    /// its tab in the interface language, which wxWidgets reads to make the item's accelerator.
    /// </summary>
    public string? Shortcut { get; init; }

    /// <summary>
    /// More shortcuts that run the command, each a single keystroke written as <see cref="Shortcut"/>
    /// is, such as Redo's "Ctrl+Shift+Z" beside its "Ctrl+Y": the menu item shows only
    /// <see cref="Shortcut"/>, and the window's own accelerators take these. Empty for none.
    /// </summary>
    public IReadOnlyList<string> ExtraShortcuts { get; init; } = [];

    /// <summary>What the command does. Called on the GUI thread, only while <see cref="CanRun"/>.</summary>
    public required Action Run { get; init; }

    /// <summary>
    /// What happens when the command is asked for while it can't be done, from a shortcut, since its
    /// menu items are disabled while a menu is open, such as Undo saying there is nothing to undo; null
    /// for nothing.
    /// </summary>
    public Action? Refused { get; init; }

    /// <summary>Whether the command can be done now; null when it always can.</summary>
    public Func<bool>? IsEnabled { get; init; }

    /// <summary>Whether the command can be done now.</summary>
    public bool CanRun => IsEnabled?.Invoke() ?? true;

    /// <summary>
    /// The menu item's text: the label, then a tab and the shortcut when it has one, its keys named in the
    /// interface language (<see cref="KeyNames"/>), a chord's ending in a no-break space (<see cref="ChordEnd"/>).
    /// </summary>
    public string MenuLabel => Shortcut switch {
        null => Label,
        _ when IsChord => $"{Label}\t{KeyNames.Show(Shortcut)}{ChordEnd}",
        _ => $"{Label}\t{RightToLeftText.Show(KeyNames.Show(Shortcut))}",
    };

    /// <summary>
    /// Whether the shortcut has a mark on its item (<see cref="RightToLeftText"/>), as "Ctrl+," has in Hebrew:
    /// wxWidgets can't read it then, so it makes no accelerator, and the window's own take the shortcut.
    /// </summary>
    internal bool IsShortcutMarked => Shortcut is not null && !IsChord && RightToLeftText.Show(Shortcut) != Shortcut;

    /// <summary>Whether the shortcut is a chord of two keystrokes, such as "Ctrl+K S".</summary>
    public bool IsChord => Shortcut?.Trim().Contains(' ', StringComparison.Ordinal) == true;

    /// <summary>
    /// What ends a chord's shortcut on its menu item: a no-break space. wxWidgets makes an item's
    /// accelerator of the text after the tab, and reads "Ctrl+K Ctrl+O" as Ctrl+O, taking "K Ctrl"
    /// for a modifier it doesn't know; ending on a key it can't name, it makes none, and the chord
    /// stays <see cref="ChordHandler"/>'s. Windows shows the space as a space, and screen readers say
    /// nothing of it; wxWidgets trims only spaces below 127.
    /// </summary>
    internal const char ChordEnd = '\u00A0';
}
