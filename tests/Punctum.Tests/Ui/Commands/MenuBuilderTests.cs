using AwesomeAssertions;
using Oire.Punctum.Ui.Commands;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui.Commands;

public sealed class MenuBuilderTests {
    /// <summary><c>WM_INITMENUPOPUP</c> (<c>WinUser.h</c>): a menu is about to open.</summary>
    private const int WmInitMenuPopup = 0x0117;

    /// <summary><c>WM_UNINITMENUPOPUP</c> (<c>WinUser.h</c>): a menu has closed.</summary>
    private const int WmUninitMenuPopup = 0x0125;

    private static AppCommand Command(
        CommandId id,
        CommandMenu menu,
        int group,
        string label,
        string? shortcut = null
    ) => new() {
        Id = id,
        Menu = menu,
        Group = group,
        Label = label,
        Shortcut = shortcut,
        Run = () => { },
    };

    /// <summary>
    /// Builds the menu bar for <paramref name="commands"/>, runs <paramref name="check"/> on it, and
    /// frees it.
    /// </summary>
    private static Task WithBar(IEnumerable<AppCommand> commands, Action<MenuBar> check) => Gui.Run(() => {
        CommandCatalog catalog = new();
        foreach (var command in commands) {
            catalog.Add(command);
        }

        // On a frame, which destroys it with itself.
        Frame frame = new(null, nameof(MenuBuilderTests));
        try {
            frame.MenuBar = MenuBuilder.Build(catalog);
            check(frame.MenuBar!);
        } finally {
            frame.Destroy();
        }
    });

    // Extra shortcuts send their command's id, as its item's own shortcut does.
    [Fact]
    public Task GivesTheFrameAnAcceleratorForEachExtraShortcut() => Gui.Run(() => {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Undo, CommandMenu.Edit, 0, "&Undo", "Ctrl+Z"));
        catalog.Add(Command(CommandId.Redo, CommandMenu.Edit, 0, "&Redo", "Ctrl+Y") with {
            ExtraShortcuts = ["Ctrl+Shift+Z"],
        });
        Frame frame = new(null, nameof(MenuBuilderTests));
        try {
            MenuBuilder.Attach(frame, catalog);

            frame.Accelerators.Should().ContainSingle().Which.Should().Match<Accelerator>(accelerator =>
                accelerator.Id == (int)CommandId.Redo
                && accelerator.Key == (KeyCode)'Z'
                && accelerator.Modifiers == (KeyModifiers.Control | KeyModifiers.Shift));
            frame.MenuBar!.FindItem((int)CommandId.Redo)!.Label.Should().Be("&Redo\tCtrl+Y");
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task PutsTheItemsInTheOrderOfTheirGroupsWithASeparatorBetweenGroups() => WithBar(
        [
            Command(CommandId.Exit, CommandMenu.File, 9, "E&xit", "Alt+F4"),
            Command(CommandId.Open, CommandMenu.File, 0, "&Open...", "Ctrl+O"),
            Command(CommandId.Cut, CommandMenu.File, 0, "Cu&t"),
        ],
        bar => {
            var items = bar.GetMenu(0)!.Items;
            items.Select(item => item.IsSeparator ? "-" : item.Label)
                .Should().Equal("&Open...\tCtrl+O", "Cu&t", "-", "E&xit\tAlt+F4");
            items[0].Id.Should().Be((int)CommandId.Open);
        }
    );

    [Fact]
    public Task LeavesOutAMenuNoCommandIsOnAndKeepsTheMenusOrder() => WithBar(
        [
            Command(CommandId.About, CommandMenu.Help, 0, "&About"),
            Command(CommandId.OpenLogFolder, CommandMenu.Help, 0, "Open &Log Folder"),
            Command(CommandId.Open, CommandMenu.File, 0, "&Open..."),
            Command(CommandId.Exit, CommandMenu.File, 1, "E&xit"),
        ],
        bar => Enumerable.Range(0, bar.MenuCount).Select(bar.GetMenuLabel).Should().Equal("&File", "&Help")
    );

    [Fact]
    public Task BuildsOneMenuOnItsOwnOrNoneWithoutCommands() => Gui.Run(() => {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.NextTab, CommandMenu.Window, 0, "&Next Tab", "Ctrl+Tab"));
        catalog.Add(Command(CommandId.PreviousTab, CommandMenu.Window, 0, "&Previous Tab", "Ctrl+Shift+Tab"));

        MenuBuilder.BuildMenu(catalog, CommandMenu.Edit).Should().BeNull();
        var menu = MenuBuilder.BuildMenu(catalog, CommandMenu.Window)!;
        try {
            menu.Items.Select(item => item.Label).Should().Equal("&Next Tab\tCtrl+Tab", "&Previous Tab\tCtrl+Shift+Tab");
        } finally {
            menu.Dispose();
        }
    });

    [Fact]
    public Task RefusesAMenuWithASingleItem() => Gui.Run(() => {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Open, CommandMenu.File, 0, "&Open..."));
        catalog.Add(Command(CommandId.Exit, CommandMenu.File, 1, "E&xit"));
        catalog.Add(Command(CommandId.About, CommandMenu.Help, 0, "&About"));

        var build = () => MenuBuilder.Build(catalog);

        build.Should().Throw<InvalidOperationException>().WithMessage("*Help menu*About alone*");
    });

    [Fact]
    public Task TitlesEveryMenuWithAMnemonic() => Gui.Run(() => {
        // The explorer's context menu is on no menu of the bar, and has no title.
        var onTheBar = Enum.GetValues<CommandMenu>().Where(menu => menu != CommandMenu.Explorer).ToList();
        foreach (var menu in onTheBar) {
            CommandCatalog.HasMnemonic(MenuBuilder.TitleOf(menu)).Should().BeTrue();
        }

        onTheBar.Select(MenuBuilder.TitleOf).Should().Equal("&File", "&Edit", "&View", "&Window", "&Help");
    });

    [Fact]
    public Task PutsTheExplorersCommandsOnNoMenuOfTheBar() {
        AppCommand[] commands = [
            Command(CommandId.Open, CommandMenu.File, 0, "&Open...", "Ctrl+O"),
            Command(CommandId.New, CommandMenu.File, 0, "&New", "Ctrl+N"),
            Command(CommandId.RenameItem, CommandMenu.Explorer, 0, "Re&name", "F2"),
            Command(CommandId.DeleteItem, CommandMenu.Explorer, 0, "&Delete", "Delete"),
        ];
        return WithBar(commands, bar => {
            bar.MenuCount.Should().Be(1);
            bar.FindItem((int)CommandId.RenameItem).Should().BeNull();

            CommandCatalog catalog = new();
            foreach (var command in commands) {
                catalog.Add(command);
            }

            using var explorer = MenuBuilder.BuildMenu(catalog, CommandMenu.Explorer);
            explorer!.Items.Select(item => item.Label).Should().Equal("Re&name\tF2", "&Delete\tDelete");
        });
    }

    private static AppCommand Radio(CommandId id, string label, Func<bool> isChecked) => new() {
        Id = id,
        Menu = CommandMenu.File,
        Group = 1,
        Submenu = "Line &Endings",
        Label = label,
        Kind = MenuItemKind.Radio,
        IsChecked = isChecked,
        Run = () => { },
    };

    [Fact]
    public Task PutsTheCommandsOfASubmenuInItWhereTheFirstOfThemGoes() => WithBar(
        [
            Command(CommandId.Open, CommandMenu.File, 0, "&Open..."),
            Radio(CommandId.LineEndingLf, "&LF", () => true),
            Command(CommandId.Exit, CommandMenu.File, 2, "E&xit"),
            Radio(CommandId.LineEndingCrLf, "&CRLF", () => false),
        ],
        bar => {
            var items = bar.GetMenu(0)!.Items;
            items.Select(item => item.IsSeparator ? "-" : item.Label)
                .Should().Equal("&Open...", "-", "Line &Endings", "-", "E&xit");
            var submenu = items[2].SubMenu!;
            submenu.Items.Select(item => item.Label).Should().Equal("&LF", "&CRLF");
            submenu.Items.Select(item => item.Id).Should().Equal((int)CommandId.LineEndingLf, (int)CommandId.LineEndingCrLf);
        }
    );

    // The menu opening is told to the frame, as Windows tells it, so its handler checks the items.
    [Fact]
    public Task ChecksARadioItemAsItsMenuOpens() => Gui.Run(() => {
        var isCrLf = false;
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Open, CommandMenu.File, 0, "&Open..."));
        catalog.Add(Radio(CommandId.LineEndingLf, "&LF", () => !isCrLf));
        catalog.Add(Radio(CommandId.LineEndingCrLf, "&CRLF", () => isCrLf));
        Frame frame = new(null, nameof(MenuBuilderTests));
        try {
            MenuBuilder.Attach(frame, catalog);
            var lf = frame.MenuBar!.FindItem((int)CommandId.LineEndingLf)!;
            var crLf = frame.MenuBar!.FindItem((int)CommandId.LineEndingCrLf)!;
            var nativeMenu = NativeMethods.GetSubMenu(NativeMethods.GetMenu(frame.NativeHandle), 0);

            isCrLf = true;
            TomNativeMethods.SendMessage(frame.NativeHandle, WmInitMenuPopup, nativeMenu, 0);
            TomNativeMethods.SendMessage(frame.NativeHandle, WmUninitMenuPopup, nativeMenu, 0);

            crLf.IsChecked.Should().BeTrue();
            lf.IsChecked.Should().BeFalse("checking a radio item unchecks the others of its group");
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task RefusesASubmenuWithASingleItem() => Gui.Run(() => {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Open, CommandMenu.File, 0, "&Open..."));
        catalog.Add(Radio(CommandId.LineEndingLf, "&LF", () => true));

        var build = () => MenuBuilder.Build(catalog);

        build.Should().Throw<InvalidOperationException>().WithMessage("*submenu Line &Endings*LineEndingLf alone*");
    });
}
