using AwesomeAssertions;
using Oire.Stilion.Ui.Commands;

namespace Oire.Stilion.Tests.Ui.Commands;

public sealed class CommandCatalogTests {
    private static AppCommand Command(
        CommandId id,
        string label = "&Open...",
        string? shortcut = null,
        Action? run = null,
        Func<bool>? isEnabled = null
    ) => new() {
        Id = id,
        Menu = CommandMenu.File,
        Group = 0,
        Label = label,
        Shortcut = shortcut,
        Run = run ?? (() => { }),
        IsEnabled = isEnabled,
    };

    [Fact]
    public void KeepsTheCommandsInTheOrderTheyWereAdded() {
        CommandCatalog catalog = new();
        var open = Command(CommandId.Open, shortcut: "Ctrl+O");
        var exit = Command(CommandId.Exit, "E&xit", "Alt+F4");

        catalog.Add(open);
        catalog.Add(exit);

        catalog.Commands.Should().Equal(open, exit);
        catalog.Find(CommandId.Exit).Should().BeSameAs(exit);
        catalog.Find((int)CommandId.Open).Should().BeSameAs(open);
    }

    [Fact]
    public void FindsNothingForAnIdItDoesNotHave() {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Open));

        catalog.Find(CommandId.About).Should().BeNull();
        catalog.Find(5100).Should().BeNull("a menu item's id may be no command's");
    }

    [Fact]
    public void RunsACommandOnlyWhenItCanBeDone() {
        CommandCatalog catalog = new();
        var runs = 0;
        var isEnabled = false;
        catalog.Add(Command(CommandId.Cut, "Cu&t", run: () => runs++, isEnabled: () => isEnabled));

        catalog.Run(CommandId.Cut).Should().BeFalse();
        runs.Should().Be(0);

        isEnabled = true;
        catalog.Run(CommandId.Cut).Should().BeTrue();
        runs.Should().Be(1);
        catalog.Run(CommandId.About).Should().BeFalse("the catalog has no such command");
    }

    [Fact]
    public void ListsWhatCanBeDoneAsTheMenusHaveItAfterWhatWasUsedLast() {
        CommandCatalog catalog = new();
        var canCut = false;
        catalog.Add(Command(CommandId.About, "&About") with { Menu = CommandMenu.Help });
        catalog.Add(Command(CommandId.Exit, "E&xit") with { Group = 9 });
        catalog.Add(Command(CommandId.Cut, "Cu&t", isEnabled: () => canCut) with { Menu = CommandMenu.Edit });
        catalog.Add(Command(CommandId.Open));
        catalog.Add(Command(CommandId.New, "&New"));
        IEnumerable<CommandId> Ids() => catalog.ListEnabled().Select(static command => command.Id);

        Ids().Should().Equal(CommandId.Open, CommandId.New, CommandId.Exit, CommandId.About);

        catalog.NoteUsed(CommandId.About);
        catalog.NoteUsed(CommandId.Cut);
        catalog.NoteUsed(CommandId.New);
        catalog.NoteUsed(CommandId.About);
        catalog.Run(CommandId.Exit);
        Ids().Should().Equal(CommandId.About, CommandId.New, CommandId.Open, CommandId.Exit);

        canCut = true;
        Ids().Should().Equal(CommandId.About, CommandId.New, CommandId.Cut, CommandId.Open, CommandId.Exit);
    }

    [Fact]
    public void DoesWhatACommandDoesWhenRefusedWhenItCantBeDone() {
        CommandCatalog catalog = new();
        var runs = 0;
        var refusals = 0;
        var isEnabled = false;
        catalog.Add(Command(CommandId.Undo, "&Undo", run: () => runs++, isEnabled: () => isEnabled) with {
            Refused = () => refusals++,
        });

        catalog.Run(CommandId.Undo).Should().BeFalse();
        (runs, refusals).Should().Be((0, 1));

        isEnabled = true;
        catalog.Run(CommandId.Undo).Should().BeTrue();
        (runs, refusals).Should().Be((1, 1), "a command that can be done isn't refused");
    }

    [Fact]
    public void FindsACommandByAnExtraShortcutAsByItsOwn() {
        CommandCatalog catalog = new();
        var redo = Command(CommandId.Redo, "&Redo", "Ctrl+Y") with { ExtraShortcuts = ["Ctrl+Shift+Z"] };

        catalog.Add(redo);

        catalog.FindByShortcut("Ctrl+Y").Should().BeSameAs(redo);
        catalog.FindByShortcut("Shift+Ctrl+Z").Should().BeSameAs(redo);
        redo.MenuLabel.Should().Be("&Redo\tCtrl+Y", "the item shows its own shortcut alone");
    }

    [Theory]
    [InlineData("Ctrl+Z", "the shortcut is another command's")]
    [InlineData("Ctrl+Y", "the extra shortcut is the command's own")]
    [InlineData("Ctrl+Alt+Z", "Ctrl+Alt with a letter is AltGr's")]
    [InlineData("Ctrl+K Z", "an accelerator can't wait for a second key")]
    public void RefusesAnExtraShortcutThatBreaksARule(string extra, string because) {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Undo, "&Undo", "Ctrl+Z"));
        var redo = Command(CommandId.Redo, "&Redo", "Ctrl+Y") with { ExtraShortcuts = [extra] };

        var add = () => catalog.Add(redo);

        add.Should().Throw<ArgumentException>(because);
        catalog.Find(CommandId.Redo).Should().BeNull();
        catalog.FindByShortcut("Ctrl+Y").Should().BeNull("a command refused leaves none of its shortcuts behind");
    }

    [Fact]
    public void RefusesAShortcutTakenByAnotherCommandsExtraShortcut() {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Redo, "&Redo", "Ctrl+Y") with { ExtraShortcuts = ["Ctrl+Shift+Z"] });

        var add = () => catalog.Add(Command(CommandId.Undo, "&Undo", "Ctrl+Shift+Z"));

        add.Should().Throw<ArgumentException>().WithMessage("*Redo*");
    }

    [Fact]
    public void ShowsTheShortcutAfterATabInTheMenuLabel() {
        Command(CommandId.Open, shortcut: "Ctrl+O").MenuLabel.Should().Be("&Open...\tCtrl+O");
        Command(CommandId.About, "&About").MenuLabel.Should().Be("&About");
    }

    [Fact]
    public void RefusesAnIdTakenAlready() {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Open));

        var add = () => catalog.Add(Command(CommandId.Open, "&Open again"));

        add.Should().Throw<ArgumentException>().WithMessage("*Open*already*");
        catalog.Commands.Should().ContainSingle();
    }

    [Theory]
    [InlineData("Ctrl+O", "Ctrl+O")]
    [InlineData("Ctrl+O", "ctrl+o")]
    [InlineData("Ctrl+Shift+S", "Shift+Ctrl+S")]
    [InlineData("Ctrl+K Ctrl+O", "ctrl+k ctrl+o")]
    public void RefusesAShortcutTakenAlready(string taken, string again) {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Open, shortcut: taken));

        var add = () => catalog.Add(Command(CommandId.Exit, "E&xit", again));

        add.Should().Throw<ArgumentException>().WithMessage("*Open's already*");
        catalog.Find(CommandId.Exit).Should().BeNull();
    }

    // On layouts with AltGr, Ctrl+Alt is AltGr: AltGr+O is ó in Polish.
    [Theory]
    [InlineData("Ctrl+Alt+O")]
    [InlineData("Alt+Ctrl+o")]
    [InlineData("Ctrl+Alt+Shift+S")]
    [InlineData("Ctrl+K Ctrl+Alt+S")]
    public void RefusesCtrlAltWithALetter(string shortcut) {
        var add = () => new CommandCatalog().Add(Command(CommandId.Open, shortcut: shortcut));

        add.Should().Throw<ArgumentException>().WithMessage("*Ctrl+Alt with a letter*");
    }

    // Some graphics drivers rotate the screen on Ctrl+Alt with an arrow, and NVDA and JAWS move
    // through tables with it: the user's decision (Task 27a).
    [Theory]
    [InlineData("Ctrl+Alt+Right")]
    [InlineData("Alt+Ctrl+left")]
    [InlineData("Ctrl+Alt+Up")]
    [InlineData("Ctrl+Alt+Shift+Down")]
    [InlineData("Ctrl+K Ctrl+Alt+Right")]
    public void RefusesCtrlAltWithAnArrow(string shortcut) {
        var add = () => new CommandCatalog().Add(Command(CommandId.Open, shortcut: shortcut));

        add.Should().Throw<ArgumentException>().WithMessage("*Ctrl+Alt with an arrow*");
    }

    [Fact]
    public void RefusesCtrlAltWithAnArrowAsAnExtraShortcut() {
        var add = () => new CommandCatalog().Add(Command(CommandId.Open, shortcut: "Ctrl+O") with { ExtraShortcuts = ["Ctrl+Alt+Left"] });

        add.Should().Throw<ArgumentException>().WithMessage("*Ctrl+Alt with an arrow*");
    }

    [Theory]
    [InlineData("Ctrl+K Right")]
    [InlineData("Alt+Right")]
    [InlineData("Ctrl+Alt+5")]
    [InlineData("Alt+O")]
    [InlineData("Ctrl+Shift+O")]
    [InlineData("Ctrl+,")]
    [InlineData("Ctrl++")]
    [InlineData("Shift+F1")]
    public void TakesOtherShortcuts(string shortcut) {
        CommandCatalog catalog = new();

        catalog.Add(Command(CommandId.Open, shortcut: shortcut));

        catalog.Find(CommandId.Open)!.Shortcut.Should().Be(shortcut);
    }

    [Theory]
    [InlineData("Alt+1")]
    [InlineData("alt+9")]
    public void KeepsAltWithADigitForTheWindowMenusDocuments(string shortcut) {
        var add = () => new CommandCatalog().Add(Command(CommandId.Open, shortcut: shortcut));

        add.Should().Throw<ArgumentException>().WithMessage("*kept for the open documents on the Window menu*");
    }

    [Theory]
    [InlineData("Alt+0")]
    [InlineData("Ctrl+1")]
    [InlineData("Alt+Shift+1")]
    public void TakesOtherDigitShortcuts(string shortcut) {
        CommandCatalog catalog = new();

        catalog.Add(Command(CommandId.Open, shortcut: shortcut));

        catalog.Find(CommandId.Open)!.Shortcut.Should().Be(shortcut);
    }

    [Theory]
    [InlineData("F1")]
    [InlineData("f1")]
    public void KeepsF1ForTheUserManual(string shortcut) {
        var add = () => new CommandCatalog().Add(Command(CommandId.About, "&About", shortcut));

        add.Should().Throw<ArgumentException>().WithMessage("*F1*User Manual*");
    }

    [Theory]
    [InlineData("Open")]
    [InlineData("Open &")]
    [InlineData("Fish && Chips")]
    [InlineData("")]
    public void RefusesALabelWithoutAMnemonic(string label) {
        var add = () => new CommandCatalog().Add(Command(CommandId.Open, label));

        add.Should().Throw<ArgumentException>().WithMessage("*mnemonic*");
    }

    [Theory]
    [InlineData("&Open", true)]
    [InlineData("E&xit", true)]
    [InlineData("Fish && &Chips", true)]
    [InlineData("&&Open", false)]
    [InlineData("Open", false)]
    [InlineData(null, false)]
    public void TellsWhetherALabelHasAMnemonic(string? label, bool hasMnemonic) =>
        CommandCatalog.HasMnemonic(label).Should().Be(hasMnemonic);

    [Theory]
    [InlineData("ctrl+o", "Ctrl+O")]
    [InlineData("Shift+Alt+Ctrl+F4", "Ctrl+Alt+Shift+F4")]
    [InlineData("Control+K  s", "Ctrl+K S")]
    [InlineData("Ctrl++", "Ctrl++")]
    [InlineData("Ctrl+,", "Ctrl+,")]
    public void WritesAShortcutOneWay(string shortcut, string normalized) =>
        CommandCatalog.Normalize(shortcut).Should().Be(normalized);

    [Fact]
    public void RejectsAMissingCommand() {
        var add = () => new CommandCatalog().Add(null!);

        add.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void FindsAChordAndWhatStartsIt() {
        CommandCatalog catalog = new();
        var saveAll = Command(CommandId.SaveAll, "Save A&ll", "Ctrl+K S");
        catalog.Add(saveAll);

        catalog.StartsChord("Ctrl+K").Should().BeTrue();
        catalog.StartsChord("ctrl+k").Should().BeTrue("a keystroke is compared written one way");
        catalog.StartsChord("Ctrl+S").Should().BeFalse();
        catalog.StartsChord("S").Should().BeFalse();
        catalog.FindByShortcut("Ctrl+K S").Should().BeSameAs(saveAll);
        catalog.FindByShortcut("control+K s").Should().BeSameAs(saveAll);
        catalog.FindByShortcut("Ctrl+K Ctrl+S").Should().BeNull();
    }

    [Fact]
    public void RefusesAKeystrokeThatStartsAChordAsAShortcutOfItsOwn() {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.SaveAll, "Save A&ll", "Ctrl+K S"));

        var add = () => catalog.Add(Command(CommandId.Open, shortcut: "Ctrl+K"));

        add.Should().Throw<ArgumentException>().WithMessage("*starts a chord*");
    }

    [Fact]
    public void RefusesAChordStartedByAnotherCommandsShortcut() {
        CommandCatalog catalog = new();
        catalog.Add(Command(CommandId.Open, shortcut: "Ctrl+K"));

        var add = () => catalog.Add(Command(CommandId.SaveAll, "Save A&ll", "Ctrl+K S"));

        add.Should().Throw<ArgumentException>().WithMessage("*starts with Open's shortcut*");
    }

    [Fact]
    public void RefusesAChordOfMoreThanTwoKeystrokes() {
        var add = () => new CommandCatalog().Add(Command(CommandId.SaveAll, "Save A&ll", "Ctrl+K Ctrl+S S"));

        add.Should().Throw<ArgumentException>().WithMessage("*more than two keystrokes*");
    }

    [Fact]
    public void KeepsTheChordRulesForEveryKeystroke() {
        var add = () => new CommandCatalog().Add(Command(CommandId.SaveAll, "Save A&ll", "Ctrl+K F1"));

        add.Should().Throw<ArgumentException>().WithMessage("*F1*");
    }
}
