using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Ui;
using Oire.Punctum.Ui.Commands;
using WxKit;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// Find and Replace in a main window: seeding the dialog, the matches selected and announced, wrapping,
/// replacing one match and every match, the current tab followed, and the commands.
/// </summary>
public sealed class FindReplaceControllerTests {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>
    /// Shows a main window at a fixed size, holding <paramref name="text"/> as a plain-text file just
    /// opened, runs <paramref name="body"/> with it and what it announced, and destroys it, the Find
    /// dialog with it.
    /// </summary>
    private static Task WithWindow(string text, Func<MainWindow, CapturingAnnouncer, Task> body, string extension = ".txt") =>
        Gui.Run(async () => {
            CapturingAnnouncer announcer = new();
            var window = MainWindowBuilder.Build(announcer);
            try {
                window.Size = window.FromDip(WindowSize);
                MainWindowBuilder.ShowInBackground(window);
                window.ShowText(text, extension);
                await body(window, announcer);
            } finally {
                window.Destroy();
            }
        });

    private static Task WithWindow(string text, Action<MainWindow, CapturingAnnouncer> body, string extension = ".txt") =>
        WithWindow(text, (window, announcer) => {
            body(window, announcer);
            return Task.CompletedTask;
        }, extension);

    /// <summary>Opens the Find dialog with <paramref name="query"/> in its Find field, and forgets what was announced.</summary>
    private static void OpenWith(MainWindow window, CapturingAnnouncer announcer, string query, bool isReplace = false) {
        if (isReplace) {
            window.FindReplace.ShowReplace();
        } else {
            window.FindReplace.ShowFind();
        }

        window.FindReplace.Dialog!.FindField.Value = query;
        announcer.Clear();
    }

    /// <summary>The editor's selection, start and end.</summary>
    private static (int Start, int End) SelectionOf(MainWindow window) =>
        (window.Editor.SelectionStart, window.Editor.SelectionStart + window.Editor.SelectionLength);

    /// <summary><paramref name="count"/> lines "line N", with "needle here" on line <paramref name="needleLine"/>, from 0.</summary>
    private static string LinesWithNeedle(int count, int needleLine) => String.Join(
        '\n',
        Enumerable.Range(0, count).Select(line => line == needleLine ? "    needle here" : $"line {line + 1}")
    );

    [Fact]
    public Task SeedsTheDialogWithTheSelection() => WithWindow("a cat sat", (window, _) => {
        window.Editor.SetSelection(2, 5);

        window.FindReplace.ShowFind();

        var dialog = window.FindReplace.Dialog!;
        dialog.IsShown.Should().BeTrue();
        dialog.IsReplaceMode.Should().BeFalse();
        dialog.FindField.Value.Should().Be("cat");
        dialog.FindField.SelectionLength.Should().Be(3, "typing replaces it");
        Window.FindFocus().Should().BeSameAs(dialog.FindField, "the user asked for the dialog");

        window.FindReplace.ShowReplace();
        dialog.IsReplaceMode.Should().BeTrue();
        dialog.FindField.Value.Should().Be("cat");
        Window.FindFocus().Should().BeSameAs(dialog.FindField);
    });

    [Theory]
    [InlineData(0, 0, "concat")]
    [InlineData(3, 0, "concat")]
    [InlineData(6, 0, "concat")]
    [InlineData(7, 0, "dog_2")]
    [InlineData(12, 0, "dog_2")]
    [InlineData(13, 0, null)]
    [InlineData(14, 0, "имя")]
    [InlineData(17, 0, "имя")]
    [InlineData(1, 3, "onc")]
    [InlineData(4, 9, "at dog_2 ")]
    [InlineData(4, 11, null)]
    public Task FindsTheSeed(int start, int length, string? expected) =>
        WithWindow("concat dog_2 \nимя", (window, _) => {
            window.Editor.SetSelection(start, start + length);

            FindReplaceController.FindSeed(window.Page).Should().Be(expected);
        });

    [Fact]
    public Task KeepsTheQueryWithNothingToSeedAndEscapesASeedForARegularExpression() =>
        WithWindow("a.b \n x", (window, _) => {
            window.Editor.SetSelection(0, 3);
            window.FindReplace.ShowFind();
            var dialog = window.FindReplace.Dialog!;
            dialog.FindField.Value.Should().Be("a.b");

            dialog.RegularExpressionBox.IsChecked = true;
            window.FindReplace.ShowFind();
            dialog.FindField.Value.Should().Be(@"a\.b", "the selection is found as it is");

            window.Editor.SetSelection(3, 6);
            window.FindReplace.ShowFind();
            dialog.FindField.Value.Should().Be(@"a\.b", "a selection over two lines seeds nothing");
        });

    [Fact]
    public Task SelectsTheNextMatchAndSaysItsLine() => WithWindow(LinesWithNeedle(300, 250), (window, announcer) => {
        window.Editor.SetSelection(0, 0);
        OpenWith(window, announcer, "NEEDLE");

        window.FindReplace.FindNext();

        var start = window.Page.Lines.GetLineStart(250) + 4;
        SelectionOf(window).Should().Be((start, start + 6));
        announcer.Announced.Should().Equal(("Line 251: needle here", AnnouncementPriority.Medium));
        window.Page.Viewport.GetVisibleLines(window.Page.Lines.LineCount).Contains(250)
            .Should().BeTrue("the match is scrolled into view");
        window.FindReplace.Dialog!.Message.Label.Should().BeEmpty();
        window.FindReplace.Dialog.IsShown.Should().BeTrue();
        Window.FindFocus().Should().BeSameAs(window.FindReplace.Dialog.FindField, "finding leaves the focus where it was");
        window.Page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task WrapsBothWaysAndSaysSo() => WithWindow("cat\ndog\ncat", (window, announcer) => {
        window.Editor.SetSelection(8, 11);
        OpenWith(window, announcer, "cat");

        window.FindReplace.FindNext();

        SelectionOf(window).Should().Be((0, 3));
        announcer.Messages.Should().Equal("Wrapped to the top. Line 1: cat");
        window.FindReplace.Dialog!.Message.Label.Should().Be("Wrapped to the top.");
        window.GetStatusText(StatusBarField.Message).Should().Be("Wrapped to the top.");

        announcer.Clear();
        window.FindReplace.FindPrevious();

        SelectionOf(window).Should().Be((8, 11));
        announcer.Messages.Should().Equal("Wrapped to the bottom. Line 3: cat");

        announcer.Clear();
        window.FindReplace.FindPrevious();
        SelectionOf(window).Should().Be((0, 3));
        announcer.Messages.Should().Equal("Line 1: cat");
        window.FindReplace.Dialog.Message.Label.Should().BeEmpty();
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
    });

    [Fact]
    public Task SaysWhatItCantFind() => WithWindow("cat dog", (window, announcer) => {
        window.Editor.SetSelection(1, 1);
        OpenWith(window, announcer, "zebra");

        window.FindReplace.FindNext();

        announcer.Announced.Should().Equal(("Can't find zebra.", AnnouncementPriority.Medium));
        window.FindReplace.Dialog!.Message.Label.Should().Be("Can't find zebra.");
        window.GetStatusText(StatusBarField.Message).Should().Be("Can't find zebra.");
        SelectionOf(window).Should().Be((1, 1), "the selection stays");
    });

    [Fact]
    public Task SaysWhyABadPatternCantBeSearchedFor() => WithWindow("a(b", (window, announcer) => {
        OpenWith(window, announcer, "a(b");
        window.FindReplace.Dialog!.RegularExpressionBox.IsChecked = true;

        window.FindReplace.FindNext();

        var message = announcer.Messages.Should().ContainSingle().Subject;
        message.Should().StartWith("The regular expression has a problem at character ");
        message.Should().EndWith(": a ( has no ) to close it.");
        window.FindReplace.Dialog.Message.Label.ReplaceLineEndings(" ").Should().Be(message);

        announcer.Clear();
        window.FindReplace.Dialog.FindField.Value = String.Empty;
        window.FindReplace.FindNext();
        announcer.Messages.Should().Equal("Type what to find.");
    });

    [Fact]
    public Task DescribesEveryProblem() => Gui.Run(() => {
        FindReplaceController.Describe(TextSearchError.EmptyQuery).Should().Be("Type what to find.");
        FindReplaceController.Describe(
            new TextSearchError(TextSearchErrorKind.TimedOut, System.Text.RegularExpressions.RegexParseError.Unknown, -1, "x")
        ).Should().Be("The search took too long and was stopped.");
        var error = new TextSearcher("[z-a]", new TextSearchOptions { IsRegularExpression = true }).Error!;
        FindReplaceController.Describe(error).Should().Be(
            $"The regular expression has a problem at character {error.Position + 1}: a range in [ ] goes backwards, such as z-a."
        );
        FindReplaceController.Describe(
            new TextSearchError(TextSearchErrorKind.BadPattern, System.Text.RegularExpressions.RegexParseError.Unknown, -1, "x")
        ).Should().Be("The regular expression has a problem: it isn't one .NET can read.");
    });

    [Fact]
    public Task SaysALineCutAndWithoutItsIndentation() => Gui.Run(() => {
        FindReplaceController.DescribeLine(0, "\t  int x = 1;  ").Should().Be("Line 1: int x = 1;");
        FindReplaceController.DescribeLine(4, "   ").Should().Be("Line 5, blank.");
        FindReplaceController.DescribeLine(9, new string('x', 100)).Should().Be("Line 10: " + new string('x', 80));
        var emoji = new string('x', 79) + "😀" + "tail";
        FindReplaceController.DescribeLine(0, emoji).Should().Be("Line 1: " + new string('x', 79), "never half a surrogate pair");
    });

    [Fact]
    public Task F3WithNothingToFindOpensTheDialog() => WithWindow("cat", (window, _) => {
        window.Editor.SetSelection(3, 3);

        window.ProcessCommand((int)CommandId.FindNext).Should().BeTrue();

        window.FindReplace.Dialog!.IsShown.Should().BeTrue();
        window.FindReplace.Dialog.FindField.Value.Should().Be("cat", "the word at the caret");
        SelectionOf(window).Should().Be((3, 3), "nothing was found yet");
    });

    [Fact]
    public Task F3FromTheEditorLeavesTheFocusThere() => WithWindow("cat dog cat", (window, announcer) => {
        OpenWith(window, announcer, "cat");
        window.FindReplace.Dialog!.Hide();
        window.Editor.SetFocus();
        window.Editor.SetSelection(0, 0);

        window.ProcessCommand((int)CommandId.FindNext).Should().BeTrue();
        window.ProcessCommand((int)CommandId.FindNext).Should().BeTrue();

        SelectionOf(window).Should().Be((8, 11));
        window.FindReplace.Dialog.IsShown.Should().BeFalse("F3 doesn't open the dialog when there's a query");
        Window.FindFocus().Should().BeSameAs(window.Editor);
        announcer.Messages.Should().Equal("Line 1: cat dog cat", "Line 1: cat dog cat");

        window.ProcessCommand((int)CommandId.FindPrevious).Should().BeTrue();
        SelectionOf(window).Should().Be((0, 3));
    });

    [Fact]
    public Task CanLeaveAMatchFoundFromTheEditorToTheScreenReader() => WithWindow("cat dog cat", (window, announcer) => {
        OpenWith(window, announcer, "cat");
        window.FindReplace.Dialog!.Hide();
        window.FindReplace.IsMatchAnnouncedFromEditor = false;
        window.Editor.SetSelection(0, 0);

        window.FindReplace.FindNext();

        SelectionOf(window).Should().Be((0, 3));
        announcer.Messages.Should().BeEmpty();

        window.FindReplace.Dialog.FindField.Value = "zebra";
        window.FindReplace.FindNext();
        announcer.Messages.Should().Equal(["Can't find zebra."], "only a match is left to the screen reader");
    });

    [Fact]
    public Task EscapeGivesTheEditorTheFocusBack() => WithWindow("cat", async (window, announcer) => {
        OpenWith(window, announcer, "cat");
        var dialog = window.FindReplace.Dialog!;

        await KeyPresser.Post(dialog.FindField.NativeHandle, KeyPresser.Escape, () => !dialog.IsShown);

        Window.FindFocus().Should().BeSameAs(window.Editor);
    });

    [Fact]
    public Task ReplacesTheMatchSelectedThenShowsTheNext() => WithWindow("cat dog cat", (window, announcer) => {
        window.Editor.SetSelection(0, 3);
        OpenWith(window, announcer, "cat", isReplace: true);
        window.FindReplace.Dialog!.ReplaceField.Value = "cow";

        window.FindReplace.Replace();

        window.Editor.Value.Should().Be("cow dog cat");
        SelectionOf(window).Should().Be((8, 11), "the next match");
        announcer.Messages.Should().Equal("Replaced. Line 1: cow dog cat");

        announcer.Clear();
        window.FindReplace.Replace();

        window.Editor.Value.Should().Be("cow dog cow");
        SelectionOf(window).Should().Be((8, 11), "with no match left, what was put in");
        announcer.Messages.Should().Equal("Replaced. No more matches.");
        window.FindReplace.Dialog.Message.Label.Should().Be("Replaced. No more matches.");

        announcer.Clear();
        window.FindReplace.Replace();
        window.Editor.Value.Should().Be("cow dog cow", "the selection isn't a match");
        announcer.Messages.Should().Equal("Can't find cat.");

        window.Page.Undo().Should().BeTrue();
        window.Editor.Value.Should().Be("cow dog cat", "each Replace is one undo");
    });

    [Fact]
    public Task FindsBeforeReplacingASelectionThatIsNotAMatch() => WithWindow("cat dog cat", (window, announcer) => {
        window.Editor.SetSelection(4, 7);
        OpenWith(window, announcer, "cat", isReplace: true);
        window.FindReplace.Dialog!.ReplaceField.Value = "cow";

        window.FindReplace.Replace();

        window.Editor.Value.Should().Be("cat dog cat");
        SelectionOf(window).Should().Be((8, 11));
        announcer.Messages.Should().Equal("Line 1: cat dog cat");
        window.Editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task ReplacesEveryMatchInOneUndoableEdit() => WithWindow("a cat\nthe dog\na cat.", (window, announcer) => {
        // "dog" selected, between the matches.
        window.Editor.SetSelection(10, 13);
        OpenWith(window, announcer, "cat", isReplace: true);
        window.FindReplace.Dialog!.ReplaceField.Value = "lion";

        window.FindReplace.ReplaceAll().Should().Be(2);

        window.Editor.Value.Should().Be("a lion\nthe dog\na lion.");
        announcer.Announced.Should().Equal(("Replaced 2 matches.", AnnouncementPriority.Medium));
        window.FindReplace.Dialog.Message.Label.Should().Be("Replaced 2 matches.");
        SelectionOf(window).Should().Be((11, 14), "the selection stays on the same text");
        window.Editor.GetRange(11, 14).Should().Be("dog");
        window.Page.Document.IsModified.Should().BeTrue();

        announcer.Clear();
        window.ProcessCommand((int)CommandId.Undo).Should().BeTrue();

        window.Editor.Value.Should().Be("a cat\nthe dog\na cat.", "one undo takes every replacement back");
        window.Editor.CanUndo.Should().BeFalse();
        announcer.Messages.Should().Equal(["Undo: lion and 2 more lines replaced by cat and 2 more lines."],
            "the undo announcer reads the stretch from the first match to the last");
    });

    [Fact]
    public Task SaysReplacedOneInTheSingular() => WithWindow("one cat", (window, announcer) => {
        OpenWith(window, announcer, "cat", isReplace: true);
        window.FindReplace.Dialog!.ReplaceField.Value = "dog";

        window.FindReplace.ReplaceAll().Should().Be(1);

        announcer.Messages.Should().Equal("Replaced 1 match.");
    });

    [Fact]
    public Task ReplacesWithGroupsAndKeepsTheColors() => WithWindow("int a = 1;\nint b = 2;", (window, announcer) => {
        OpenWith(window, announcer, @"(\w) = (\d)", isReplace: true);
        var dialog = window.FindReplace.Dialog!;
        dialog.RegularExpressionBox.IsChecked = true;
        dialog.ReplaceField.Value = "$2 = $1";

        window.FindReplace.ReplaceAll().Should().Be(2);

        window.Editor.Value.Should().Be("int 1 = a;\nint 2 = b;");
        window.Page.IsColored.Should().BeTrue();
    }, ".cs");

    [Fact]
    public Task ChangesNothingWhenNothingIsFoundOrEveryMatchStaysTheSame() => WithWindow("cat cat", (window, announcer) => {
        OpenWith(window, announcer, "zebra", isReplace: true);
        window.FindReplace.Dialog!.ReplaceField.Value = "x";

        window.FindReplace.ReplaceAll().Should().Be(0);

        announcer.Messages.Should().Equal("Can't find zebra.");
        window.Editor.CanUndo.Should().BeFalse();

        announcer.Clear();
        window.FindReplace.Dialog.FindField.Value = "cat";
        window.FindReplace.Dialog.ReplaceField.Value = "cat";
        window.FindReplace.ReplaceAll().Should().Be(2);

        announcer.Messages.Should().Equal("Replaced 2 matches.");
        window.Editor.CanUndo.Should().BeFalse("nothing changed");
        window.Page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task RefusesToReplaceInAReadOnlyFile() => WithWindow("cat", (window, announcer) => {
        window.Editor.IsEditable = false;
        window.Editor.SetSelection(0, 3);
        OpenWith(window, announcer, "cat", isReplace: true);
        window.FindReplace.Dialog!.ReplaceField.Value = "dog";

        window.FindReplace.Replace();
        window.FindReplace.ReplaceAll().Should().Be(0);

        window.Editor.Value.Should().Be("cat");
        announcer.Messages.Should().Equal(
            "The file is read-only, so nothing was replaced.",
            "The file is read-only, so nothing was replaced."
        );
        window.FindReplace.FindNext();
        SelectionOf(window).Should().Be((0, 3), "finding still works");
    });

    [Fact]
    public Task FollowsTheCurrentTab() => WithWindow("cat in the first", (window, announcer) => {
        OpenWith(window, announcer, "zebra");
        window.FindReplace.FindNext();
        window.FindReplace.Dialog!.Message.Label.Should().NotBeEmpty();
        var first = window.Page;

        var second = window.Tabs.AddUntitled();
        window.Tabs.Current.Should().BeSameAs(second);
        window.FindReplace.Dialog.Message.Label.Should().BeEmpty("it was about the other tab");
        second.ShowText("the second cat", ".txt");
        second.Editor.SetSelection(0, 0);
        window.FindReplace.Dialog.FindField.Value = "cat";
        announcer.Clear();

        window.FindReplace.FindNext();

        (second.Editor.SelectionStart, second.Editor.SelectionLength).Should().Be((11, 3));
        first.Editor.SelectionLength.Should().Be(0);
        announcer.Messages.Should().Equal("Line 1: the second cat");
    });

    [Fact]
    public Task SaysNoFileIsOpen() => WithWindow("cat", async (window, announcer) => {
        OpenWith(window, announcer, "cat");
        (await window.Tabs.CloseAsync(window.Page)).Should().BeTrue();

        window.FindReplace.FindNext();
        window.FindReplace.ReplaceAll().Should().Be(0);

        announcer.Messages.Should().Equal("No file is open.", "No file is open.");
        window.Commands.Find(CommandId.Find)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.FindNext)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.Replace)!.CanRun.Should().BeFalse();
    });

    [Fact]
    public Task PutsTheCommandsOnTheEditMenuBeforeGoToLine() => WithWindow("cat", (window, _) => {
        var edit = window.MenuBar!.GetMenu(1)!;
        var ids = edit.Items.Where(item => !item.IsSeparator).Select(item => item.Id).ToList();
        var find = ids.IndexOf((int)CommandId.Find);

        ids.Skip(find).Take(6).Should().Equal(
            (int)CommandId.Find,
            (int)CommandId.FindNext,
            (int)CommandId.FindPrevious,
            (int)CommandId.Replace,
            (int)CommandId.GoToLine,
            (int)CommandId.SelectAll
        );
        window.Commands.Find(CommandId.Find)!.MenuLabel.Should().Be("&Find...\tCtrl+F");
        window.Commands.Find(CommandId.FindNext)!.MenuLabel.Should().Be("Find &Next\tF3");
        window.Commands.Find(CommandId.FindPrevious)!.MenuLabel.Should().Be("Find Pre&vious\tShift+F3");
        window.Commands.Find(CommandId.Replace)!.MenuLabel.Should().Be("R&eplace...\tCtrl+H");
    });

    [Fact]
    public Task OpensFromItsCommands() => WithWindow("cat", (window, _) => {
        window.ProcessCommand((int)CommandId.Replace).Should().BeTrue();
        window.FindReplace.Dialog!.IsReplaceMode.Should().BeTrue();

        window.ProcessCommand((int)CommandId.Find).Should().BeTrue();
        window.FindReplace.Dialog.IsReplaceMode.Should().BeFalse();
        window.FindReplace.Dialog.IsShown.Should().BeTrue();
    });

    [Fact]
    public Task FindsFromTheDialogsKeys() => WithWindow("cat dog cat", async (window, announcer) => {
        window.Editor.SetSelection(0, 0);
        OpenWith(window, announcer, "cat");
        var field = window.FindReplace.Dialog!.FindField;

        await KeyPresser.Post(field.NativeHandle, KeyPresser.Return, () => window.Editor.SelectionLength > 0);
        SelectionOf(window).Should().Be((0, 3));

        await KeyPresser.Post(field.NativeHandle, KeyPresser.F3, () => window.Editor.SelectionStart == 8);
        await KeyPresser.PostWithShift(field.NativeHandle, KeyPresser.F3, () => window.Editor.SelectionStart == 0);

        Window.FindFocus().Should().BeSameAs(field, "finding from the dialog leaves the focus in it");
        announcer.Messages.Should().HaveCount(3);
    });
}
