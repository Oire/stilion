using AwesomeAssertions;
using Oire.Punctum.Editing;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Tests.Ui;
using Oire.Punctum.Ui;
using Oire.Punctum.Ui.Commands;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Editing;

/// <summary>
/// What Undo and Redo say: the sentence for each kind of change, and, in a main window shown at a
/// fixed size, what Edit, Undo and Edit, Redo announce, captured, never spoken.
/// </summary>
public sealed class UndoAnnouncerTests {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary><c>WM_COMMAND</c> (<c>WinUser.h</c>).</summary>
    private const int WmCommand = 0x0111;

    /// <summary>The virtual key of the letter Z, its capital's code (<c>WinUser.h</c>).</summary>
    private const int Z = 'Z';

    private const string Sample = "class Sample {\n    string text = \"hello\";\n}";

    /// <summary>
    /// Shows a main window at a fixed size, announcing into a <see cref="CapturingAnnouncer"/>, with
    /// <see cref="Sample"/> in its editor as a C# file just opened, runs <paramref name="body"/>, and
    /// destroys the window.
    /// </summary>
    private static Task WithWindow(Func<MainWindow, CapturingAnnouncer, Task> body) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            window.ShowText(Sample, ".cs");
            announcer.Clear();
            await body(window, announcer);
        } finally {
            window.Destroy();
        }
    });

    private static Task WithWindow(Action<MainWindow, CapturingAnnouncer> body) => WithWindow((window, announcer) => {
        body(window, announcer);
        return Task.CompletedTask;
    });

    /// <summary>A change of <paramref name="removed"/> to <paramref name="inserted"/>, at the start of the text.</summary>
    private static TextChange Change(string removed, string inserted) => new(
        0,
        removed,
        inserted,
        0,
        removed.Count(character => character == '\n'),
        inserted.Count(character => character == '\n')
    );

    // EditKind is internal, so the theory takes whether it's a redo.
    [Theory]
    [InlineData(false, "", "hello", "Undo: hello.")]
    [InlineData(false, "hello", "", "Undo removed: hello.")]
    [InlineData(false, "hello", "world", "Undo: hello replaced by world.")]
    [InlineData(true, "", "hello", "Redo: hello.")]
    [InlineData(true, "hello", "", "Redo removed: hello.")]
    [InlineData(true, "hello", "world", "Redo: hello replaced by world.")]
    public void SaysWhatWasPutBackTakenAwayOrReplaced(bool isRedo, string removed, string inserted, string expected) =>
        UndoAnnouncer.Describe(isRedo ? EditKind.Redo : EditKind.Undo, Change(removed, inserted)).Should().Be(expected);

    [Fact]
    public void SaysWhenTheTextStayedTheSame() {
        UndoAnnouncer.Describe(EditKind.Undo, null).Should().Be("Undo, the text is the same.");
        UndoAnnouncer.Describe(EditKind.Redo, null).Should().Be("Redo, the text is the same.");
    }

    [Fact]
    public void RefusesAnEditThatIsNeitherAnUndoNorARedo() {
        var describe = () => UndoAnnouncer.Describe(EditKind.Edit, Change("", "x"));

        describe.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void CutsLongTextToItsFirst80CharactersAndCountsTheLinesAfter() {
        var first = new string('a', 70) + " " + new string('b', 30);
        var text = first + "\n    second line\n\n    third line\n";

        var shortened = UndoAnnouncer.Shorten(text);

        shortened.Should().Be(first[..UndoAnnouncer.MaxShownLength] + " and 2 more lines");
        UndoAnnouncer.Shorten("one\ntwo").Should().Be("one and 1 more line");
        UndoAnnouncer.Shorten(first).Should().Be(first[..UndoAnnouncer.MaxShownLength]);
    }

    [Fact]
    public void ReadsALineWithoutItsIndentationOrItsLineBreak() {
        UndoAnnouncer.Shorten("    int x = 1;\n").Should().Be("int x = 1;");
        UndoAnnouncer.Shorten("\n    int x = 1;").Should().Be("int x = 1;");
    }

    // A screen reader would read spaces, tabs and line breaks alone as nothing at all.
    [Theory]
    [InlineData("\n", "1 line break")]
    [InlineData("\n    \n", "2 line breaks")]
    [InlineData(" ", "1 space")]
    [InlineData("    ", "4 spaces")]
    [InlineData("\t\t", "2 tabs")]
    [InlineData(" \t", "blank text")]
    public void SaysWhatBlankTextIs(string text, string expected) =>
        UndoAnnouncer.Shorten(text).Should().Be(expected);

    [Fact]
    public void SaysNothingForAnEditThatIsNoUndoOrRedo() {
        CapturingAnnouncer announcer = new();
        UndoAnnouncer undo = new(announcer);

        undo.Announce(new EditedEventArgs(Change("", "x"), EditKind.Edit, isUndoOrRedo: true, "x", 0));

        announcer.Announced.Should().BeEmpty("typing is echoed by the screen reader, and a guessed undo may be typing");
    }

    [Fact]
    public Task UndoAndRedoSayWhatTypingPutInAtMediumPriority() => WithWindow((window, announcer) => {
        var position = Sample.IndexOf("hello", StringComparison.Ordinal);
        window.Editor.SetSelection(position, position);
        window.Editor.WriteText("big ");
        announcer.Announced.Should().BeEmpty("typing says nothing");

        window.Commands.Run(CommandId.Undo).Should().BeTrue();
        window.Editor.Value.Should().Be(Sample);
        window.Commands.Run(CommandId.Redo).Should().BeTrue();
        window.Editor.Value.Should().Be(Sample.Insert(position, "big "));

        announcer.Announced.Should().Equal(
            ("Undo removed: big.", AnnouncementPriority.Medium),
            ("Redo: big.", AnnouncementPriority.Medium)
        );
    });

    [Fact]
    public Task UndoAndRedoSayWhatADeleteTookAway() => WithWindow((window, announcer) => {
        var position = Sample.IndexOf("hello", StringComparison.Ordinal);
        window.Editor.SetSelection(position, position + "hello".Length);
        window.Commands.Run(CommandId.Delete).Should().BeTrue();

        window.Commands.Run(CommandId.Undo);
        window.Commands.Run(CommandId.Redo);

        announcer.Messages.Should().Equal("Undo: hello.", "Redo removed: hello.");
    });

    [Fact]
    public Task UndoAndRedoSayWhatReplacedWhat() => WithWindow((window, announcer) => {
        var position = Sample.IndexOf("hello", StringComparison.Ordinal);
        window.Editor.SetSelection(position, position + "hello".Length);
        window.Editor.WriteText("world");

        window.Commands.Run(CommandId.Undo);
        window.Commands.Run(CommandId.Redo);

        announcer.Messages.Should().Equal("Undo: world replaced by hello.", "Redo: hello replaced by world.");
    });

    [Fact]
    public Task ALongMultiLineUndoIsCut() => WithWindow((window, announcer) => {
        var first = "// " + new string('x', 100);
        var pasted = first + "\nint a = 1;\nint b = 2;\n";
        window.Editor.SetSelection(0, 0);
        window.Editor.WriteText(pasted);

        window.Commands.Run(CommandId.Undo);

        announcer.Messages.Should().Equal($"Undo removed: {first[..UndoAnnouncer.MaxShownLength]} and 2 more lines.");
    });

    [Fact]
    public Task SaysThereIsNothingToUndoOrRedo() => WithWindow((window, announcer) => {
        window.Editor.CanUndo.Should().BeFalse("the file was just opened");

        window.Commands.Run(CommandId.Undo).Should().BeFalse();
        window.Commands.Run(CommandId.Redo).Should().BeFalse();

        window.Editor.Value.Should().Be(Sample);
        announcer.Announced.Should().Equal(
            ("Nothing to undo.", AnnouncementPriority.Medium),
            ("Nothing to redo.", AnnouncementPriority.Medium)
        );
    });

    // The shortcuts reach the frame as its menu item's id, which runs the command through the catalog.
    [Fact]
    public Task UndoesFromTheMenuItemsIdAsItsShortcutSendsIt() => WithWindow((window, announcer) => {
        window.Editor.SetSelection(0, 0);
        window.Editor.WriteText("x");

        window.ProcessCommand((int)CommandId.Undo).Should().BeTrue();
        window.ProcessCommand((int)CommandId.Undo).Should().BeTrue();

        window.Editor.Value.Should().Be(Sample);
        announcer.Messages.Should().Equal("Undo removed: x.", "Nothing to undo.");
    });

    [Fact]
    public Task GivesRedoCtrlShiftZBesideCtrlY() => WithWindow((window, _) => {
        var redo = window.Commands.Find(CommandId.Redo)!;

        redo.Shortcut.Should().Be("Ctrl+Y", "the menu item shows Ctrl+Y");
        redo.ExtraShortcuts.Should().Equal("Ctrl+Shift+Z");
        window.Commands.FindByShortcut("Ctrl+Shift+Z").Should().BeSameAs(redo);
        window.Accelerators.Should().ContainSingle()
            .Which.Should().Match<Accelerator>(accelerator =>
                accelerator.Id == (int)CommandId.Redo
                && accelerator.Key == (KeyCode)'Z'
                && accelerator.Modifiers == (KeyModifiers.Control | KeyModifiers.Shift));
    });

    // An accelerator's WM_COMMAND says it came from one with 1 in the high word.
    [Fact]
    public Task RedoesFromItsAcceleratorsCommand() => WithWindow((window, announcer) => {
        window.Editor.SetSelection(0, 0);
        window.Editor.WriteText("x");
        window.Commands.Run(CommandId.Undo);
        announcer.Clear();

        TomNativeMethods.SendMessage(window.NativeHandle, WmCommand, (1 << 16) | (int)CommandId.Redo, 0);

        window.Editor.Value.Should().Be("x" + Sample);
        announcer.Messages.Should().Equal("Redo: x.");
    });

    // Through the message loop, as a real key press: the frame's accelerator takes Ctrl+Shift+Z
    // before RichEdit, which would do nothing with it.
    [Fact]
    public Task RedoesWithCtrlShiftZ() => WithWindow(async (window, announcer) => {
        window.Editor.SetSelection(0, 0);
        window.Editor.WriteText("x");
        window.Commands.Run(CommandId.Undo);
        announcer.Clear();

        await KeyPresser.PostWithControlAndShift(
            window.Editor.NativeHandle,
            Z,
            () => window.Editor.Value != Sample
        );

        window.Editor.Value.Should().Be("x" + Sample);
        announcer.Messages.Should().Equal("Redo: x.");
    });
}
