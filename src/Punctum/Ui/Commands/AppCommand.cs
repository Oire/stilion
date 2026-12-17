using WxKit;

namespace Oire.Punctum.Ui.Commands;

/// <summary>
/// One command of the <see cref="CommandCatalog"/>: what its menu item says and where it goes, its
/// shortcut, what it does, and whether it can be done now. Menus are built from these
/// (<see cref="MenuBuilder"/>), and Phase 2's command palette lists them.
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
    /// itself. The commands with the same submenu share it, which goes where the first of them would.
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
    /// The shortcut as a menu item shows it after its tab, in English, such as "Ctrl+O" or
    /// "Alt+F4", which wxWidgets reads to make the item's accelerator; null for none.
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
    /// What happens when the command is asked for while it can't be done, from its shortcut, since
    /// its menu items are disabled then, such as Undo saying there is nothing to undo; null for nothing.
    /// </summary>
    public Action? Refused { get; init; }

    /// <summary>Whether the command can be done now; null when it always can.</summary>
    public Func<bool>? IsEnabled { get; init; }

    /// <summary>Whether the command can be done now.</summary>
    public bool CanRun => IsEnabled?.Invoke() ?? true;

    /// <summary>The menu item's text: the label, then a tab and the shortcut when it has one.</summary>
    public string MenuLabel => Shortcut is null ? Label : $"{Label}\t{Shortcut}";
}
