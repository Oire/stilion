using AwesomeAssertions;
using Oire.Punctum.Ui.Commands;
using WxKit;

namespace Oire.Punctum.Tests.Ui.Commands;

public sealed class MenuBuilderTests {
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
        foreach (var menu in Enum.GetValues<CommandMenu>()) {
            CommandCatalog.HasMnemonic(MenuBuilder.TitleOf(menu)).Should().BeTrue();
        }

        Enum.GetValues<CommandMenu>().Select(MenuBuilder.TitleOf)
            .Should().Equal("&File", "&Edit", "&View", "&Window", "&Help");
    });
}
