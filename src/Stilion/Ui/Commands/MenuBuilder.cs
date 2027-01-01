using System.Runtime.InteropServices;
using Oire.Stilion.Utils.Constants;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// Builds a frame's menu bar from its <see cref="CommandCatalog"/>: the File, Edit, View, Go, Window
/// and Help menus, each item showing its shortcut, and each item enabled or disabled as its menu opens;
/// and the explorer's context menu (<see cref="BuildMenu"/> with <see cref="CommandMenu.Explorer"/>).
/// A command's extra shortcuts, such as Redo's Ctrl+Shift+Z, become the frame's own accelerators,
/// which send its item's id, as its shortcut does.
/// </summary>
/// <remarks>
/// <para>
/// A menu no command is on is left out, and a menu with a single item is refused: it is awkward with
/// JAWS, and the house rules forbid it, so a command waits in another menu until its own has company.
/// </para>
/// <para>
/// Items are disabled only while a menu is open. Windows doesn't send a disabled item's command
/// for its shortcut, and wxWidgets doesn't run it, so an item left disabled after its menu closed
/// would keep its shortcut from working once it could: Ctrl+X would do nothing after text was
/// selected. For a shortcut, Windows tells the frame that the item's menu opens and closes too, though
/// none does: an item disabled then would keep the command from saying why it can't be done
/// (<see cref="AppCommand.Refused"/>). So the items stay enabled unless the thread is in a menu's loop
/// (<see cref="IsMenuOpen"/>), and the catalog runs a command only when it can be done
/// (<see cref="CommandCatalog.Run"/>).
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
        frame.Accelerators = BuildAccelerators(catalog);
        frame.MenuOpened += (_, e) => {
            // wxWidgets' own handler runs after, for its update events.
            e.Skip();
            if (e.Menu is { } menu) {
                ShowState(menu, catalog, IsMenuOpen());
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

    /// <summary>
    /// The accelerators for <paramref name="catalog"/>'s extra shortcuts
    /// (<see cref="AppCommand.ExtraShortcuts"/>), and for a shortcut wxWidgets can't read on its item
    /// (<see cref="AppCommand.IsShortcutMarked"/>), each sending its command's id, which its menu item
    /// takes as it takes its shortcut's: like the menu's, they reach the frame before the focused
    /// control.
    /// </summary>
    internal static List<Accelerator> BuildAccelerators(CommandCatalog catalog) {
        ArgumentNullException.ThrowIfNull(catalog);

        return [
            .. catalog.Commands.SelectMany(static command =>
                (command.IsShortcutMarked ? command.ExtraShortcuts.Prepend(command.Shortcut!) : command.ExtraShortcuts)
                    .Select(shortcut => Accelerator.Parse(shortcut, (int)command.Id))
            ),
        ];
    }

    /// <summary>The menu bar for <paramref name="catalog"/>.</summary>
    /// <exception cref="InvalidOperationException">A menu would hold a single item.</exception>
    internal static MenuBar Build(CommandCatalog catalog) {
        ArgumentNullException.ThrowIfNull(catalog);

        MenuBar bar = new();
        // The explorer's context menu is on no menu of the bar.
        foreach (var kind in Enum.GetValues<CommandMenu>().Where(kind => kind != CommandMenu.Explorer)) {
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
            .Where(command => command.Menu == kind && command.HasMenuItem)
            .OrderBy(command => command.Group)
            .ToList();
        if (commands.Count == 0) {
            return null;
        }

        // A submenu is one item of the menu, wherever its first command goes.
        var itemCount = commands.Count(command => command.Submenu is null)
            + commands.Where(command => command.Submenu is not null).Select(command => command.Submenu).Distinct().Count();
        if (itemCount == 1) {
            throw new InvalidOperationException(
                $"The {kind} menu would hold {commands[0].Submenu ?? commands[0].Id.ToString()} alone; "
                + "no menu holds a single item."
            );
        }

        Menu menu = new();
        Dictionary<string, Menu> submenus = new(StringComparer.Ordinal);
        int? group = null;
        foreach (var command in commands) {
            if (command.Submenu is { } label && submenus.TryGetValue(label, out var shared)) {
                AppendCommand(shared, command, catalog);
                continue;
            }

            if (group is { } previous && previous != command.Group) {
                menu.AppendSeparator();
            }

            group = command.Group;
            if (command.Submenu is { } submenuLabel) {
                var submenuCommands = commands.Count(other => other.Submenu == submenuLabel);
                if (submenuCommands == 1) {
                    throw new InvalidOperationException(
                        $"The submenu {submenuLabel} would hold {command.Id} alone; no menu holds a single item."
                    );
                }

                Menu submenu = new();
                submenus.Add(submenuLabel, submenu);
                AppendCommand(submenu, command, catalog);
                menu.AppendSubMenu(submenu, submenuLabel);
                continue;
            }

            AppendCommand(menu, command, catalog);
        }

        return menu;
    }

    /// <summary>Appends <paramref name="command"/>'s item to <paramref name="menu"/>, running it through the catalog.</summary>
    private static void AppendCommand(Menu menu, AppCommand command, CommandCatalog catalog) {
        var id = command.Id;
        menu.Append((int)id, command.MenuLabel, kind: command.Kind).Click += (_, _) => catalog.Run(id);
    }

    /// <summary>Where the menu <paramref name="kind"/> is on <paramref name="frame"/>'s menu bar, or null when it has none.</summary>
    internal static int? PositionOf(Frame frame, CommandMenu kind) {
        ArgumentNullException.ThrowIfNull(frame);

        if (frame.MenuBar is not { } bar) {
            return null;
        }

        var title = TitleOf(kind);
        for (var position = 0; position < bar.Menus.Count; position++) {
            if (String.Equals(bar.GetMenuLabel(position), title, StringComparison.Ordinal)) {
                return position;
            }
        }

        return null;
    }

    /// <summary>The title of the menu <paramref name="kind"/>, with its mnemonic.</summary>
    internal static string TitleOf(CommandMenu kind) => kind switch {
        CommandMenu.File => _("&File"),
        CommandMenu.Edit => _("&Edit"),
        CommandMenu.View => _("&View"),
        // TRANSLATORS: A menu, of the commands that go to a file, to a line or to a result of a search.
        CommandMenu.Go => _("&Go"),
        CommandMenu.Window => _("&Window"),
        CommandMenu.Help => _("&Help"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// Whether the GUI thread is in a menu's loop: false as Windows says a menu opens for its item's
    /// shortcut alone.
    /// </summary>
    private static bool IsMenuOpen() {
        GuiThreadInfo info = new() { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return NativeMethods.GetGUIThreadInfo(NativeMethods.GetCurrentThreadId(), ref info)
            && (info.Flags & GuiThread.InMenuMode) != 0;
    }

    /// <summary>
    /// As <paramref name="menu"/> opens: checks each of its check or radio items whose command says so,
    /// and, when it <paramref name="isOpen"/> for real, enables each item whose command can be done now
    /// and disables the rest; its submenus' items too, since a submenu opening may not be told.
    /// </summary>
    private static void ShowState(Menu menu, CommandCatalog catalog, bool isOpen) {
        foreach (var item in menu.Items) {
            if (item.SubMenu is { } submenu) {
                ShowState(submenu, catalog, isOpen);
            } else if (catalog.Find(item.Id) is { } command) {
                if (isOpen) {
                    item.IsEnabled = command.CanRun;
                }

                // A radio item is only ever checked, which unchecks the others of its group.
                if (command.IsChecked?.Invoke() is { } check
                    && check != item.IsChecked
                    && (check || command.Kind != MenuItemKind.Radio)) {
                    item.IsChecked = check;
                }
            }
        }
    }

    /// <summary>
    /// As <paramref name="menu"/> closes: enables every item, its submenus' too, so every shortcut
    /// reaches its command.
    /// </summary>
    private static void EnableAll(Menu menu, CommandCatalog catalog) {
        foreach (var item in menu.Items) {
            if (item.SubMenu is { } submenu) {
                EnableAll(submenu, catalog);
            } else if (catalog.Find(item.Id) is not null) {
                item.IsEnabled = true;
            }
        }
    }
}
