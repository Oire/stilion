using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// View, Command Palette: a <see cref="FilterListDialog"/> of commands, each as its menu and its name, such as "File: Save
/// As", with its shortcut. It only gives the one chosen: the command runs once the dialog is gone and the focus is back
/// where it was, so it starts from there. Every member must be called on the GUI thread.
/// </summary>
internal sealed class CommandPaletteDialog: FilterListDialog {
    /// <summary>Creates the dialog over <paramref name="parent"/>, listing <paramref name="commands"/> in their order.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="commands">The commands, which can all be done now.</param>
    /// <param name="announcer">What says how many commands match.</param>
    public CommandPaletteDialog(Window parent, IReadOnlyList<AppCommand> commands, IAnnouncer announcer) : base(
        parent,
        new FilterListLabels(
            // TRANSLATORS: The title of the dialog that lists every command of the menus, to find one by its name and run it.
            _("Command Palette"),
            // TRANSLATORS: The field over the list of commands: only the commands with these letters are listed.
            _("&Command:"),
            // TRANSLATORS: The list of commands to run.
            _("C&ommands:"),
            _("Commands")
        ),
        [.. (commands ?? throw new ArgumentNullException(nameof(commands))).Select(ItemOf)],
        announcer
    ) { }

    /// <summary>The command the user chose; null when none is selected.</summary>
    internal CommandId? Chosen => ChosenItem?.Tag as CommandId?;

    private static FilterListItem ItemOf(AppCommand command) {
        // TRANSLATORS: A command in the list of all of them: {0} is its menu, {1} the command, as in "File: Save As".
        var text = _("{0}: {1}", MenuNameOf(command.Menu), MenuText.NameOf(command.Label));
        return new FilterListItem(text, command.Shortcut is { } shortcut ? KeyNames.Show(shortcut) : null, command.Id) {
            SearchedText = RightToLeftText.Remove(text),
        };
    }

    /// <summary>What <paramref name="menu"/> is called: the explorer, for the commands of its context menu.</summary>
    private static string MenuNameOf(CommandMenu menu) =>
        menu == CommandMenu.Explorer ? ExplorerPane.Title : MenuText.NameOf(MenuBuilder.TitleOf(menu));
}
