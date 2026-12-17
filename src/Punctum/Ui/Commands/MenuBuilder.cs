using WxKit;
using static WxKit.Gettext;

namespace Oire.Punctum.Ui.Commands;

/// <summary>
/// Builds a frame's menu bar from its <see cref="CommandCatalog"/>: the File, Edit, View, Window and
/// Help menus, each item showing its shortcut, and each item enabled or disabled as its menu opens.
/// </summary>
/// <remarks>
/// <para>
/// A menu no command is on is left out, and a menu with a single item is refused: it is awkward with
/// JAWS, and the house rules forbid it, so a command waits in another menu until its own has company.
/// </para>
/// <para>
/// Items are disabled only while their menu is open. Windows doesn't send a disabled item's command
/// for its shortcut, and wxWidgets doesn't run it, so an item left disabled after its menu closed
/// would keep its shortcut from working once it could: Ctrl+X would do nothing after text was
/// selected. Between menus every item is enabled, and the catalog runs a command only when it can
/// be done (<see cref="CommandCatalog.Run"/>).
/// </para>
/// </remarks>
internal static class MenuBuilder {
    /// <summary>
    /// Gives <paramref name="frame"/> a menu bar built from <paramref name="catalog"/>, each item
    /// running its command through the catalog. Must be called on the GUI thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">A menu would hold a single item.</exception>
    public static void Attach(Frame frame, CommandCatalog catalog) {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(catalog);

        frame.MenuBar = Build(catalog);
        frame.MenuOpened += (_, e) => {
            // wxWidgets' own handler runs after, for its update events.
            e.Skip();
            if (e.Menu is { } menu) {
                ShowEnabled(menu, catalog);
            }
        };
        frame.MenuClosed += (_, e) => {
            // wxWidgets' own handler puts back what the status bar said before the menu opened.
            e.Skip();
            if (e.Menu is { } menu) {
                EnableAll(menu, catalog);
            }
        };
    }

    /// <summary>The menu bar for <paramref name="catalog"/>.</summary>
    /// <exception cref="InvalidOperationException">A menu would hold a single item.</exception>
    internal static MenuBar Build(CommandCatalog catalog) {
        ArgumentNullException.ThrowIfNull(catalog);

        MenuBar bar = new();
        foreach (var kind in Enum.GetValues<CommandMenu>()) {
            if (BuildMenu(catalog, kind) is { } menu) {
                bar.Append(menu, TitleOf(kind));
            }
        }

        return bar;
    }

    /// <summary>
    /// The menu <paramref name="kind"/> for <paramref name="catalog"/>, each item running its command
    /// through the catalog, or null when no command is on it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The menu would hold a single item.</exception>
    internal static Menu? BuildMenu(CommandCatalog catalog, CommandMenu kind) {
        ArgumentNullException.ThrowIfNull(catalog);

        // OrderBy is stable: within a group, the items come in the order they were added.
        var commands = catalog.Commands
            .Where(command => command.Menu == kind)
            .OrderBy(command => command.Group)
            .ToList();
        if (commands.Count == 0) {
            return null;
        }

        if (commands.Count == 1) {
            throw new InvalidOperationException(
                $"The {kind} menu would hold {commands[0].Id} alone; no menu holds a single item."
            );
        }

        Menu menu = new();
        int? group = null;
        foreach (var command in commands) {
            if (group is { } previous && previous != command.Group) {
                menu.AppendSeparator();
            }

            group = command.Group;
            var id = command.Id;
            menu.Append((int)id, command.MenuLabel).Click += (_, _) => catalog.Run(id);
        }

        return menu;
    }

    /// <summary>The title of the menu <paramref name="kind"/>, with its mnemonic.</summary>
    internal static string TitleOf(CommandMenu kind) => kind switch {
        CommandMenu.File => _("&File"),
        CommandMenu.Edit => _("&Edit"),
        CommandMenu.View => _("&View"),
        CommandMenu.Window => _("&Window"),
        CommandMenu.Help => _("&Help"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// As <paramref name="menu"/> opens: enables each of its items whose command can be done now, and
    /// disables the rest.
    /// </summary>
    private static void ShowEnabled(Menu menu, CommandCatalog catalog) {
        foreach (var item in menu.Items) {
            if (catalog.Find(item.Id) is { } command) {
                item.IsEnabled = command.CanRun;
            }
        }
    }

    /// <summary>As <paramref name="menu"/> closes: enables every item, so every shortcut reaches its command.</summary>
    private static void EnableAll(Menu menu, CommandCatalog catalog) {
        foreach (var item in menu.Items) {
            if (catalog.Find(item.Id) is not null) {
                item.IsEnabled = true;
            }
        }
    }
}
