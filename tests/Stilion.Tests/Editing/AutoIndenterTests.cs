using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using Indentation = Oire.Stilion.Engine.EditorConfig.Indentation;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Editing;

/// <summary>
/// Enter, Tab and Shift+Tab in an editor page: the indentation kept, put in and taken away, each one
/// undoable edit; the tab stops following the tab width; Ctrl+Tab left to the window.
/// </summary>
public sealed class AutoIndenterTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>
    /// Shows an editor page filling a frame, with <paramref name="text"/> in it, unmodified, and the
    /// focus in its editor, runs <paramref name="body"/>, and destroys the frame.
    /// </summary>
    private static Task WithPage(string text, Action<EditorPage> body) => Gui.Run(() => {
        Frame frame = new(null, nameof(AutoIndenterTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            frame.ShowWithoutActivating();
            page.ShowText(text, ".txt");
            body(page);
        } finally {
            frame.Destroy();
        }
    });

    private static void PressEnter(EditorPage page) =>
        KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.Return, '\r');

    private static void PressTab(EditorPage page) =>
        KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.Tab, '\t');

    private static void PressShiftTab(EditorPage page) =>
        KeyPresser.PressWithShift(page.Editor.NativeHandle, KeyPresser.Tab, '\t');

    /// <summary>Collects every edit the page raises from now on.</summary>
    private static List<EditedEventArgs> CollectEdits(EditorPage page) {
        List<EditedEventArgs> edits = [];
        page.Edited += (_, e) => edits.Add(e);
        return edits;
    }

    /// <summary>Undoes once, as Edit, Undo does, and checks the text is <paramref name="expected"/> again.</summary>
    private static void UndoOnceGivesBack(EditorPage page, string expected) {
        page.Undo().Should().BeTrue();
        page.Editor.Value.Should().Be(expected, "one undo takes the whole edit back");
    }

    [Theory]
    [InlineData("    int x;", "    int x;\n    ")]
    [InlineData("\t\tif (x) {", "\t\tif (x) {\n\t\t")]
    [InlineData(" \t mixed", " \t mixed\n \t ")]
    [InlineData("none", "none\n")]
    public Task EnterKeepsTheLinesIndentation(string text, string expected) => WithPage(text, page => {
        var edits = CollectEdits(page);
        page.Editor.Select(text.Length..text.Length);

        PressEnter(page);

        page.Editor.Value.Should().Be(expected);
        page.Editor.InsertionPoint.Should().Be(expected.Length);
        edits.Should().ContainSingle();
        UndoOnceGivesBack(page, text);
    });

    [Fact]
    public Task EnterKeepsOnlyTheIndentationBeforeTheInsertionPoint() => WithPage("        x", page => {
        page.Editor.Select(2..2);

        PressEnter(page);

        page.Editor.Value.Should().Be("  \n        x");
        page.Editor.InsertionPoint.Should().Be(5);
    });

    [Fact]
    public Task EnterReplacesTheSelectionWithTheLineBreakAndTheIndentation() => WithPage("    a = b;", page => {
        page.Editor.Select(6..7);

        PressEnter(page);

        page.Editor.Value.Should().Be("    a \n     b;");
        UndoOnceGivesBack(page, "    a = b;");
    });

    [Fact]
    public Task EnterKeepsTheIndentationOnALaterLine() => WithPage("first\n  second\n      third", page => {
        var end = page.Editor.LastPosition;
        page.Editor.Select(end..end);

        PressEnter(page);

        page.Editor.Value.Should().Be("first\n  second\n      third\n      ");
        page.Lines.LineCount.Should().Be(4);
    });

    [Theory]
    [InlineData("ab", 2, "ab  ")]
    [InlineData("", 0, "    ")]
    [InlineData("abcd", 4, "abcd    ")]
    [InlineData("\tx", 2, "\tx   ")]
    public Task TabPutsInSpacesToTheNextLevel(string text, int position, string expected) => WithPage(text, page => {
        page.Editor.Select(position..position);

        PressTab(page);

        page.Editor.Value.Should().Be(expected);
        page.Editor.InsertionPoint.Should().Be(expected.Length);
        UndoOnceGivesBack(page, text);
    });

    [Fact]
    public Task TabPutsInATabWhenTheEditorConfigSaysTabs() => WithPage("ab", page => {
        page.Indentation = new Indentation(IndentStyle.Tab, 4, 4);
        page.Editor.Select(1..1);

        PressTab(page);

        page.Editor.Value.Should().Be("a\tb");
        page.Editor.InsertionPoint.Should().Be(2);
    });

    [Fact]
    public Task TabReplacesASelectionWithinOneLine() => WithPage("int value;", page => {
        page.Editor.Select(4..9);

        PressTab(page);

        page.Editor.Value.Should().Be("int     ;");
        UndoOnceGivesBack(page, "int value;");
    });

    [Fact]
    public Task TabAndShiftTabIndentAndOutdentEveryLineOfASelectionEachInOneStep() {
        const string text = "a\n  b\n\nc\nd";
        return WithPage(text, page => {
            var edits = CollectEdits(page);
            // From the start of "a" into "c": "d" is left alone.
            page.Editor.Select(0..8);

            PressTab(page);

            page.Editor.Value.Should().Be("    a\n      b\n\n    c\nd", "an empty line gets no indentation");
            page.Editor.SelectionStart.Should().Be(0);
            page.Editor.SelectionLength.Should().Be(20, "the selection covers the same text");
            edits.Should().ContainSingle();
            UndoOnceGivesBack(page, text);

            page.Editor.Select(0..8);
            PressTab(page);
            PressShiftTab(page);

            page.Editor.Value.Should().Be(text);
            page.Editor.SelectionStart.Should().Be(0);
            page.Editor.SelectionLength.Should().Be(8);
            UndoOnceGivesBack(page, "    a\n      b\n\n    c\nd");
        });
    }

    [Fact]
    public Task ASelectionEndingAtALinesStartLeavesThatLineOut() => WithPage("one\ntwo\nthree", page => {
        page.Editor.Select(0..8);

        PressTab(page);

        page.Editor.Value.Should().Be("    one\n    two\nthree");
    });

    [Fact]
    public Task TheSelectionsEndsMoveWithTheTextInsideALine() => WithPage("    one\n    two", page => {
        page.Editor.Select(6..13);

        PressShiftTab(page);

        page.Editor.Value.Should().Be("one\ntwo");
        page.Editor.SelectionStart.Should().Be(2);
        page.Editor.SelectionLength.Should().Be(3, "from the e of one to the t of two, as before");
    });

    [Fact]
    public Task ShiftTabOutdentsByATabOrUpToALevelOfSpaces() => WithPage("\t\ta\n      b\n  c\nd", page => {
        page.Editor.Select(0..page.Editor.LastPosition);

        PressShiftTab(page);

        page.Editor.Value.Should().Be("\ta\n  b\nc\nd");
    });

    [Fact]
    public Task ShiftTabWithASelectionWithinOneLineOutdentsTheLine() => WithPage("        x = 1;", page => {
        page.Editor.Select(8..9);

        PressShiftTab(page);

        page.Editor.Value.Should().Be("    x = 1;");
        page.Editor.SelectionStart.Should().Be(4);
        page.Editor.SelectionLength.Should().Be(1);
    });

    [Theory]
    [InlineData("        x", 8, "    x", 4)]
    [InlineData("      x", 6, "    x", 4)]
    [InlineData("\t\tx", 2, "\tx", 1)]
    [InlineData("a  ", 3, "a", 1)]
    public Task ShiftTabWithNothingSelectedTakesAwayTheWhitespaceBackToThePreviousLevel(
        string text,
        int position,
        string expected,
        int expectedPosition
    ) => WithPage(text, page => {
        page.Editor.Select(position..position);

        PressShiftTab(page);

        page.Editor.Value.Should().Be(expected);
        page.Editor.InsertionPoint.Should().Be(expectedPosition);
        UndoOnceGivesBack(page, text);
    });

    [Fact]
    public Task ShiftTabAfterTextTakesNothingAway() => WithPage("    ab", page => {
        var edits = CollectEdits(page);
        page.Editor.Select(6..6);

        PressShiftTab(page);

        page.Editor.Value.Should().Be("    ab");
        edits.Should().BeEmpty();
        page.Editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task SaysWhatTabAndShiftTabChangedOverLinesAndNothingForATypedTab() => WithPage("one\n\ntwo\nthree", page => {
        List<string> said = [];
        page.Indenter.Announce = said.Add;

        page.Editor.Select(0..page.Editor.LastPosition);
        PressTab(page);
        PressShiftTab(page);
        PressShiftTab(page);
        page.Editor.Select(0..0);
        PressTab(page);
        PressShiftTab(page);
        PressShiftTab(page);

        said.Should().Equal(
            "Indented 3 lines.",
            "Outdented 3 lines.",
            "Nothing to outdent.",
            "Outdented.",
            "Nothing to outdent."
        );
        page.Editor.Value.Should().Be("one\n\ntwo\nthree");
    });

    [Fact]
    public Task ShiftTabOverOneLineSaysOneLine() => WithPage("    one", page => {
        List<string> said = [];
        page.Indenter.Announce = said.Add;
        page.Editor.Select(4..7);

        PressShiftTab(page);

        said.Should().Equal("Outdented 1 line.");
        page.Editor.Value.Should().Be("one");
    });

    [Fact]
    public Task AReadOnlyEditorLeavesTheKeysToRichEdit() => WithPage("    a", page => {
        page.Editor.IsEditable = false;
        page.Editor.Select(5..5);

        PressEnter(page);
        PressTab(page);

        page.Editor.Value.Should().Be("    a");
    });

    /// <summary>Checks that the tab the page's text starts with is as wide as <paramref name="columns"/> spaces.</summary>
    private static void ShouldBeAsWideAs(EditorPage page, int columns) =>
        TabStopReader.ReadWidth(page).Should().BeCloseTo(TabStopReader.WidthOf(page, columns), TabStopReader.Tolerance);

    [Fact]
    public Task TheTabStopsFollowTheTabWidthAndChangeNothingElse() => WithPage("\tx\n", page => {
        var edits = CollectEdits(page);

        page.Indentation = new Indentation(IndentStyle.Space, 2, 8);

        // The x after the tab is drawn 8 spaces in.
        ShouldBeAsWideAs(page, 8);
        page.Editor.IsModified.Should().BeFalse();
        page.Editor.CanUndo.Should().BeFalse();
        edits.Should().BeEmpty();

        page.Indentation = new Indentation(IndentStyle.Space, 4, 4);
        ShouldBeAsWideAs(page, 4);
    });

    [Fact]
    public Task TheTabStopsStayWhenNewTextIsShown() => WithPage(String.Empty, page => {
        page.Indentation = new Indentation(IndentStyle.Tab, 3, 3);

        page.ShowText("\tnew text", ".txt");

        ShouldBeAsWideAs(page, 3);
    });

    [Fact]
    public Task TheEditorConfigSetsTheIndentation() => WithPage("\tx", page => {
        page.ApplyEditorConfig(EditorConfigProperties.From(
            new Dictionary<string, string> { ["indent_style"] = "tab", ["tab_width"] = "8" }
        ));

        page.Indentation.Should().Be(new Indentation(IndentStyle.Tab, 8, 8));
        page.Document.EditorConfig.IndentStyle.Should().Be(IndentStyle.Tab);
        ShouldBeAsWideAs(page, 8);
    });

    [Fact]
    public Task ANewPageIsIndentedWithFourSpaces() => WithPage("\tx", page => {
        page.Indentation.Should().Be(Indentation.Default);
        ShouldBeAsWideAs(page, 4);
    });

    // The page has the lines of the text before an edit it had too little memory to find: they'd put the change elsewhere.
    [Fact]
    public Task WhileAnEditIsMissedEnterOnlyBreaksTheLineAndTabChangesNothing() => WithPage("  one\n  two\n", page => {
        page.BeforeReadingWhole = static () => throw new OutOfMemoryException();
        page.ReplaceRange(0, 0, "a longer first line\n");
        const string Missed = "a longer first line\n  one\n  two\n";
        page.IsBehind.Should().BeTrue();

        page.Editor.Select(20..32);
        PressTab(page);
        PressShiftTab(page);
        page.Editor.Value.Should().Be(Missed);
        page.Editor.Select(25..25);
        PressEnter(page);
        page.Editor.Value.Should().Be(Missed.Insert(25, "\n"));

        page.BeforeReadingWhole = null;
        page.Editor.Select(21..32);
        PressTab(page);
        page.Editor.Value.Should().Be("a longer first line\n      one\n\n      two\n");
        page.Text.Should().Be(page.Editor.Value);
    });

    // Ctrl+Tab goes through the window's accelerators, before the editor has the key: it chooses the
    // next tab, most recently used first, which it switches to once Ctrl is released, and types nothing.
    [Fact]
    public Task CtrlTabStillSwitchesTabs() => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        try {
            window.Size = window.FromDip(FrameSize);
            MainWindowBuilder.ShowInBackground(window);
            var first = window.Page;
            window.Tabs.AddUntitled();
            window.Tabs.Select(first);
            first.Editor.SetFocus();
            announcer.Clear();

            await KeyPresser.PostWithControl(
                first.Editor.NativeHandle,
                KeyPresser.Tab,
                () => announcer.Messages.Count > 0
            );
            KeyPresser.ReleaseControl(first.Editor.NativeHandle);

            window.Tabs.Current.Should().NotBeSameAs(first);
            first.Editor.Value.Should().BeEmpty();
            first.Document.IsModified.Should().BeFalse();
        } finally {
            window.Destroy();
        }
    });
}
