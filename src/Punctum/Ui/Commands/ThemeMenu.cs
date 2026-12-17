using Oire.Punctum.Coloring;
using Oire.Punctum.Services.Configuration;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Punctum.Ui.Commands;

/// <summary>
/// Keeps View, Theme on a frame's View menu, after the catalog's View commands: Follow Windows, then
/// every theme of the <see cref="ThemeCatalog"/> as a radio item of the same group, by the name it
/// shows, then Import Theme. The item checked is Follow Windows while the theme follows Windows, and
/// otherwise the fixed theme's. Choosing a theme fixes it.
/// </summary>
/// <remarks>
/// <para>
/// WxKit's menus can't take an item away or put one between others, so when the themes change, as
/// an import adds one, the View menu is built again and put in place of the old one
/// (<see cref="MenuBar.Replace"/>), as <see cref="WindowMenu"/> does with the Window menu.
/// </para>
/// <para>
/// A theme's item has no mnemonic: the themes are too many for a letter each, and Windows takes an
/// item with none by its first letter.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class ThemeMenu {
    /// <summary>
    /// The id of the first theme's item, the next ones following: above every <see cref="CommandId"/>
    /// and the Window menu's documents, below 32768, the most a Windows menu item's id can be.
    /// </summary>
    internal const int FirstThemeId = 30001;

    /// <summary>How many themes the menu lists at most: as many as ids are left up to 32767.</summary>
    internal const int MaxThemeCount = 32767 - FirstThemeId + 1;

    private readonly Frame frame;
    private readonly CommandCatalog catalog;
    private readonly ThemeCatalog themes;
    private readonly Func<AppearanceSettings> getAppearance;
    private readonly Action<string> chooseTheme;
    private readonly List<MenuItem> themeItems = [];
    private List<ColorTheme> listed = [];
    private MenuItem? followItem;

    /// <summary>Puts View, Theme on <paramref name="frame"/>'s View menu, and keeps it so.</summary>
    /// <param name="frame">The frame, its menu bar built from <paramref name="catalog"/> (<see cref="MenuBuilder"/>).</param>
    /// <param name="catalog">
    /// The commands: the View menu's come first, and Follow Windows and Import Theme are its
    /// <see cref="CommandId.FollowWindowsTheme"/> and <see cref="CommandId.ImportTheme"/>.
    /// </param>
    /// <param name="themes">The themes listed.</param>
    /// <param name="getAppearance">The appearance settings in force, which say the item checked.</param>
    /// <param name="chooseTheme">Fixes the theme of the name given, as its item does.</param>
    public ThemeMenu(
        Frame frame,
        CommandCatalog catalog,
        ThemeCatalog themes,
        Func<AppearanceSettings> getAppearance,
        Action<string> chooseTheme
    ) {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(themes);
        ArgumentNullException.ThrowIfNull(getAppearance);
        ArgumentNullException.ThrowIfNull(chooseTheme);

        this.frame = frame;
        this.catalog = catalog;
        this.themes = themes;
        this.getAppearance = getAppearance;
        this.chooseTheme = chooseTheme;
        Rebuild();
    }

    /// <summary>The submenu's title, with its mnemonic.</summary>
    internal static string Title => _("&Theme");

    /// <summary>The Theme submenu as it is now, or null when the frame has no View menu.</summary>
    internal Menu? Submenu { get; private set; }

    /// <summary>Follow Windows' item, or null when the frame has no View menu.</summary>
    internal MenuItem? FollowWindowsItem => followItem;

    /// <summary>The themes' items, in the order of <see cref="ThemeCatalog.Themes"/>.</summary>
    internal IReadOnlyList<MenuItem> ThemeItems => themeItems;

    /// <summary>The themes the items stand for, in their order.</summary>
    internal IReadOnlyList<ColorTheme> ListedThemes => listed;

    /// <summary>Builds the View menu again with the themes as they are now, in place of the one on the bar.</summary>
    internal void Rebuild() {
        if (MenuBuilder.PositionOf(frame, CommandMenu.View) is not { } position) {
            return;
        }

        // The menu is on the bar, so the catalog has commands for it.
        var menu = MenuBuilder.BuildMenu(catalog, CommandMenu.View)
            ?? throw new InvalidOperationException("The catalog has no command for the View menu.");
        menu.AppendSeparator();

        Menu submenu = new();
        followItem = AppendCommand(submenu, CommandId.FollowWindowsTheme);
        themeItems.Clear();
        listed = [.. themes.Themes.Take(MaxThemeCount)];
        for (var i = 0; i < listed.Count; i++) {
            // An ampersand in a theme's name stands for itself.
            var label = listed[i].DisplayName.Replace("&", "&&", StringComparison.Ordinal);
            var item = submenu.Append(FirstThemeId + i, label, kind: MenuItemKind.Radio);
            var name = listed[i].Name;
            item.Click += (_, _) => chooseTheme(name);
            themeItems.Add(item);
        }

        submenu.AppendSeparator();
        AppendCommand(submenu, CommandId.ImportTheme);
        menu.AppendSubMenu(submenu, Title);
        Submenu = submenu;

        frame.MenuBar!.Replace(position, menu, MenuBuilder.TitleOf(CommandMenu.View))?.Dispose();
        ShowChecks();
    }

    /// <summary>
    /// Checks Follow Windows while the theme follows Windows, and otherwise the fixed theme's item,
    /// if a theme of its name is listed.
    /// </summary>
    internal void ShowChecks() {
        if (followItem is null) {
            return;
        }

        var appearance = getAppearance();
        if (appearance.ThemeMode == ThemeMode.FollowWindows) {
            followItem.IsChecked = true;
            return;
        }

        var index = listed.FindIndex(
            theme => String.Equals(theme.Name, appearance.FixedTheme, StringComparison.OrdinalIgnoreCase)
        );
        if (index >= 0) {
            // A radio item is only ever checked, which unchecks the others of its group.
            themeItems[index].IsChecked = true;
        }
    }

    /// <summary>Appends the item of the catalog's command <paramref name="id"/>, running it through the catalog.</summary>
    private MenuItem AppendCommand(Menu menu, CommandId id) {
        var command = catalog.Find(id)
            ?? throw new InvalidOperationException($"The catalog has no {id} for the Theme menu.");
        var item = menu.Append((int)id, command.MenuLabel, kind: command.Kind);
        item.Click += (_, _) => catalog.Run(id);
        return item;
    }
}
