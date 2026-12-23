using Oire.Stilion.Coloring;
using Oire.Stilion.Services.Configuration;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// Keeps View, Theme on a frame's View menu, after the catalog's View commands: Follow Windows, then
/// every theme of the <see cref="ThemeCatalog"/> as a radio item of the same group, by the name it
/// shows, then Import Theme. The item checked is Follow Windows while the theme follows Windows, and
/// otherwise the fixed theme's. Choosing a theme fixes it.
/// </summary>
/// <remarks>
/// <para>
/// When the themes change, as an import adds one, their items are taken off the submenu and put on it
/// again between Follow Windows and Import Theme (<see cref="Relist"/>); the rest of the View menu
/// stays as it is.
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

    private readonly CommandCatalog catalog;
    private readonly ThemeCatalog themes;
    private readonly Func<AppearanceSettings> getAppearance;
    private readonly Action<string> chooseTheme;
    private readonly List<MenuItem> themeItems = [];
    private List<ColorTheme> listed = [];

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

        this.catalog = catalog;
        this.themes = themes;
        this.getAppearance = getAppearance;
        this.chooseTheme = chooseTheme;
        if (MenuBuilder.PositionOf(frame, CommandMenu.View) is not { } position) {
            return;
        }

        Submenu = new Menu();
        FollowWindowsItem = AppendCommand(Submenu, CommandId.FollowWindowsTheme);
        Submenu.AppendSeparator();
        AppendCommand(Submenu, CommandId.ImportTheme);
        Relist();
        var menu = frame.MenuBar!.Menus[position];
        menu.AppendSeparator();
        menu.AppendSubMenu(Submenu, Title);
    }

    /// <summary>The submenu's title, with its mnemonic.</summary>
    // TRANSLATORS: The submenu of color themes, on the View menu.
    internal static string Title => _("&Theme");

    /// <summary>The Theme submenu, or null when the frame has no View menu.</summary>
    internal Menu? Submenu { get; }

    /// <summary>Follow Windows' item, or null when the frame has no View menu.</summary>
    internal MenuItem? FollowWindowsItem { get; }

    /// <summary>The themes' items, in the order of <see cref="ThemeCatalog.Themes"/>.</summary>
    internal IReadOnlyList<MenuItem> ThemeItems => themeItems;

    /// <summary>The themes the items stand for, in their order.</summary>
    internal IReadOnlyList<ColorTheme> ListedThemes => listed;

    /// <summary>
    /// Lists the themes as they are now, after Follow Windows and in the same radio group, in place of
    /// those listed before.
    /// </summary>
    internal void Relist() {
        if (Submenu is null) {
            return;
        }

        foreach (var item in themeItems) {
            Submenu.Delete(item);
        }

        themeItems.Clear();
        listed = [.. themes.Themes.Take(MaxThemeCount)];
        for (var i = 0; i < listed.Count; i++) {
            // Follow Windows is the first item.
            var item = Submenu.Insert(
                i + 1,
                FirstThemeId + i,
                MenuText.Named(listed[i].DisplayName),
                kind: MenuItemKind.Radio
            );
            var name = listed[i].Name;
            item.Click += (_, _) => chooseTheme(name);
            themeItems.Add(item);
        }

        ShowChecks();
    }

    /// <summary>
    /// Checks Follow Windows while the theme follows Windows, and otherwise the fixed theme's item,
    /// if a theme of its name is listed.
    /// </summary>
    internal void ShowChecks() {
        if (FollowWindowsItem is null) {
            return;
        }

        var appearance = getAppearance();
        if (appearance.ThemeMode == ThemeMode.FollowWindows) {
            FollowWindowsItem.IsChecked = true;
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
