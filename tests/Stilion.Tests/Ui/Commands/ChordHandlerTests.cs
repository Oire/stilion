using AwesomeAssertions;
using Oire.Stilion.Ui.Commands;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Commands;

/// <summary>Chords of two keystrokes: waiting for the second, running its command, canceling, and saying what's no command.</summary>
public sealed class ChordHandlerTests {
    /// <summary>A catalog with Save All on Ctrl+K S and Open on Ctrl+O, a handler for it, and what it shows and says.</summary>
    private static (ChordHandler Handler, List<string> Shown, CapturingAnnouncer Announcer, Func<int> SaveAllRuns) Create() {
        var runs = 0;
        CommandCatalog catalog = new();
        catalog.Add(new AppCommand {
            Id = CommandId.SaveAll,
            Menu = CommandMenu.File,
            Group = 0,
            Label = "Save A&ll",
            Shortcut = "Ctrl+K S",
            Run = () => runs++,
        });
        catalog.Add(new AppCommand {
            Id = CommandId.Open,
            Menu = CommandMenu.File,
            Group = 0,
            Label = "&Open...",
            Shortcut = "Ctrl+O",
            Run = () => { },
        });
        List<string> shown = [];
        CapturingAnnouncer announcer = new();
        return (new ChordHandler(catalog, shown.Add, announcer), shown, announcer, () => runs);
    }

    [Fact]
    public Task WaitsForTheSecondKeyThenRunsTheCommand() => Gui.Run(() => {
        var (handler, shown, announcer, runs) = Create();

        handler.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        handler.Pending.Should().Be("Ctrl+K");
        shown.Should().Equal("Ctrl+K was pressed. Waiting for the second key.");

        handler.HandleKey(KeyCode.Control, KeyModifiers.Control).Should().BeFalse("Ctrl alone neither completes nor cancels");
        handler.Pending.Should().Be("Ctrl+K");

        handler.HandleKey((KeyCode)'S', KeyModifiers.None).Should().BeTrue();
        runs().Should().Be(1);
        handler.Pending.Should().BeNull();
        shown.Should().Equal("Ctrl+K was pressed. Waiting for the second key.", "");
        announcer.Messages.Should().Equal(["Ctrl+K was pressed. Waiting for the second key."], "the screen reader reads no status bar");
    });

    [Fact]
    public Task RunsAChordWhoseSecondKeyHasControlInsteadOfThatKeysOwnCommand() => Gui.Run(() => {
        var openFolderRuns = 0;
        var openRuns = 0;
        CommandCatalog catalog = new();
        catalog.Add(new AppCommand {
            Id = CommandId.Open,
            Menu = CommandMenu.File,
            Group = 0,
            Label = "&Open...",
            Shortcut = "Ctrl+O",
            Run = () => openRuns++,
        });
        catalog.Add(new AppCommand {
            Id = CommandId.OpenFolder,
            Menu = CommandMenu.File,
            Group = 0,
            Label = "Open &Folder...",
            Shortcut = "Ctrl+K Ctrl+O",
            Run = () => openFolderRuns++,
        });
        ChordHandler handler = new(catalog, _ => { }, new CapturingAnnouncer());

        handler.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        handler.HandleKey(KeyCode.Control, KeyModifiers.Control).Should().BeFalse("Ctrl pressed again waits on");
        handler.HandleKey((KeyCode)'O', KeyModifiers.Control).Should().BeTrue("the chord takes Ctrl+O, which goes no further");
        openFolderRuns.Should().Be(1);
        openRuns.Should().Be(0);

        handler.HandleKey((KeyCode)'O', KeyModifiers.Control).Should().BeFalse("alone, Ctrl+O goes on to its menu item");
    });

    [Fact]
    public Task LetsOtherKeysGoOn() => Gui.Run(() => {
        var (handler, shown, _, _) = Create();

        handler.HandleKey((KeyCode)'O', KeyModifiers.Control).Should().BeFalse("Ctrl+O is a shortcut of its own");
        handler.HandleKey((KeyCode)'K', KeyModifiers.None).Should().BeFalse("K alone starts no chord");
        handler.HandleKey((KeyCode)'K', KeyModifiers.Control | KeyModifiers.Shift).Should().BeFalse();

        shown.Should().BeEmpty();
    });

    [Fact]
    public Task EscapeCancelsAChord() => Gui.Run(() => {
        var (handler, shown, announcer, runs) = Create();
        handler.HandleKey((KeyCode)'K', KeyModifiers.Control);

        handler.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeTrue();

        handler.Pending.Should().BeNull();
        runs().Should().Be(0);
        shown[^1].Should().BeEmpty();
        announcer.Messages.Should().Equal(["Ctrl+K was pressed. Waiting for the second key."], "canceling says nothing more");
    });

    [Fact]
    public Task SaysWhenAChordIsNoCommand() => Gui.Run(() => {
        var (handler, shown, announcer, runs) = Create();
        handler.HandleKey((KeyCode)'K', KeyModifiers.Control);

        handler.HandleKey((KeyCode)'S', KeyModifiers.Control).Should().BeTrue();

        runs().Should().Be(0, "Ctrl+K Ctrl+S isn't Ctrl+K S");
        announcer.Messages.Should().Equal("Ctrl+K was pressed. Waiting for the second key.", "Ctrl+K Ctrl+S isn't a command.");
        shown[^1].Should().Be("Ctrl+K Ctrl+S isn't a command.");
    });

    [Fact]
    public Task CancelForgetsTheChord() => Gui.Run(() => {
        var (handler, shown, _, runs) = Create();
        handler.HandleKey((KeyCode)'K', KeyModifiers.Control);

        handler.Cancel();
        handler.HandleKey((KeyCode)'S', KeyModifiers.None).Should().BeFalse("S alone goes on to the editor");

        runs().Should().Be(0);
        shown.Should().Equal("Ctrl+K was pressed. Waiting for the second key.", "");
    });

    [Theory]
    [InlineData('K', KeyModifiers.Control, "Ctrl+K")]
    [InlineData('S', KeyModifiers.None, "S")]
    [InlineData('S', KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Shift+S")]
    [InlineData('5', KeyModifiers.Alt, "Alt+5")]
    [InlineData(',', KeyModifiers.Control, "Ctrl+,")]
    public Task WritesAKeystrokeAsTheCatalogDoes(char key, KeyModifiers modifiers, string keystroke) => Gui.Run(() =>
        ChordHandler.KeystrokeOf((KeyCode)key, modifiers).Should().Be(keystroke)
    );

    [Fact]
    public Task WritesNamedKeysAndNoneForModifiersAlone() => Gui.Run(() => {
        ChordHandler.KeystrokeOf(KeyCode.F5, KeyModifiers.None).Should().Be("F5");
        ChordHandler.KeystrokeOf(KeyCode.Escape, KeyModifiers.None).Should().Be("ESC");
        ChordHandler.KeystrokeOf(KeyCode.Shift, KeyModifiers.Shift).Should().BeNull();
        ChordHandler.KeystrokeOf(KeyCode.Alt, KeyModifiers.Alt).Should().BeNull();
        ChordHandler.KeystrokeOf(KeyCode.None, KeyModifiers.None).Should().BeNull();
    });

    // Wider and Narrower Side Bar's second keys: the keypad's arrows, with Num Lock off, too.
    [Theory]
    [InlineData(KeyCode.Right, "RIGHT")]
    [InlineData(KeyCode.Left, "LEFT")]
    [InlineData(KeyCode.NumpadRight, "RIGHT")]
    [InlineData(KeyCode.NumpadLeft, "LEFT")]
    [InlineData(KeyCode.NumpadUp, "UP")]
    [InlineData(KeyCode.NumpadDown, "DOWN")]
    public Task WritesTheArrowsAndTheKeypadsAsTheCatalogDoes(KeyCode key, string keystroke) => Gui.Run(() =>
        ChordHandler.KeystrokeOf(key, KeyModifiers.None).Should().Be(keystroke)
    );

    [Fact]
    public Task CtrlKAndAnArrowRunsItsCommand() => Gui.Run(() => {
        CommandCatalog catalog = new();
        var runs = 0;
        catalog.Add(new AppCommand {
            Id = CommandId.WiderSideBar,
            Menu = CommandMenu.View,
            Group = 0,
            Label = "Wi&der Side Bar",
            Shortcut = "Ctrl+K Right",
            Run = () => runs++,
        });
        ChordHandler handler = new(catalog, _ => { }, new CapturingAnnouncer());

        handler.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        handler.HandleKey(KeyCode.NumpadRight, KeyModifiers.None).Should().BeTrue();

        runs.Should().Be(1);
        catalog.Find(CommandId.WiderSideBar)!.MenuLabel.Should().Be("Wi&der Side Bar\tCtrl+K Right" + AppCommand.ChordEnd);
    });
}
