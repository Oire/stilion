using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui;
using Oire.Punctum.Ui.Dialogs;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui.Dialogs;

/// <summary>
/// Go to Line: what it takes and refuses, its names for screen readers, OK, Enter and Escape, and
/// lines counted as the file counts them, word wrap on or off.
/// </summary>
public sealed class GoToLineDialogTests {
    private const int LineCount = 300;

    /// <summary><c>WM_COMMAND</c> (<c>WinUser.h</c>): a button's click, its window in <c>lParam</c>.</summary>
    private const int WmCommand = 0x0111;

    /// <summary>MSAA's role of a push button (<c>ROLE_SYSTEM_PUSHBUTTON</c>, <c>oleacc.h</c>).</summary>
    private const int RolePushButton = 0x2B;

    /// <summary>The dialog's title, which <see cref="DialogCloser"/> finds it by.</summary>
    private const string Title = "Go to Line";

    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>The size the frame holding a page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>How long a modal dialog is waited for before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    /// <summary>C#, a few hundred lines.</summary>
    private static readonly string Text = SampleSources.Build(SampleLanguage.CSharp, LineCount);

    /// <summary>"line 1" to "line 3", the second 10 characters long.</summary>
    private static readonly LineMap ThreeLines = new("first\nsecond one\nthird");

    /// <summary>
    /// Shows the dialog over a frame, without waiting, for <see cref="Text"/>'s lines with line 5
    /// filled in, runs <paramref name="body"/> with it, what it announced and the positions it went
    /// to, and destroys both.
    /// </summary>
    /// <remarks>
    /// The frame is shown, so destroying the dialog hides it at once: wxWidgets doesn't hide the last
    /// window shown, which would stay on screen until the next idle time, where the next test's
    /// <see cref="DialogCloser"/> could find it in place of its own dialog.
    /// </remarks>
    private static Task WithDialog(Action<GoToLineDialog, CapturingAnnouncer, List<int>> body) => Gui.Run(() => {
        Frame frame = new(null, nameof(GoToLineDialogTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            frame.ShowWithoutActivating();
            CapturingAnnouncer announcer = new();
            List<int> wentTo = [];
            using GoToLineDialog dialog = new(frame, new LineMap(Text), 5, announcer, wentTo.Add);
            dialog.ShowWithoutActivating();
            body(dialog, announcer, wentTo);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>
    /// Shows an editor page filling a frame, holding <see cref="Text"/> as a C# file just opened, runs
    /// <paramref name="body"/>, and destroys the frame.
    /// </summary>
    private static Task WithPage(Func<Frame, EditorPage, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(GoToLineDialogTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            frame.ShowWithoutActivating();
            page.ShowText(Text, ".cs");
            await body(frame, page);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>The first line after the fourth with 4 characters or more, from 0, and where it starts.</summary>
    private static (int Line, int Start) LongLineOf(EditorPage page) {
        var line = Enumerable.Range(4, page.Lines.LineCount - 4).First(line => page.Lines.GetLineLength(line) >= 4);
        return (line, page.Lines.GetLineStart(line));
    }

    /// <summary>Clicks the dialog's OK button, as Windows tells its dialog of a click.</summary>
    private static void ClickOk(GoToLineDialog dialog) =>
        TomNativeMethods.SendMessage(dialog.NativeHandle, WmCommand, StandardId.Ok, dialog.OkButton.NativeHandle);

    /// <summary>The position <paramref name="text"/> asks for in <paramref name="lines"/>, or the problem with it.</summary>
    private static (int Position, string? Problem) Find(string text, LineMap lines) {
        var problem = GoToLineDialog.FindPosition(text, lines, out var position);
        return (position, problem);
    }

    [Fact]
    public Task TakesALineToItsStart() => Gui.Run(() => {
        Find("1", ThreeLines).Should().Be((0, null));
        Find("2", ThreeLines).Should().Be((6, null));
        Find("3", ThreeLines).Should().Be((17, null), "the last line");
        Find(" 2 ", ThreeLines).Should().Be((6, null), "spaces around the number");
        Find("002", ThreeLines).Should().Be((6, null));
        Find("1", new LineMap(String.Empty)).Should().Be((0, null), "an empty text has one line");
    });

    [Fact]
    public Task TakesALineAndAColumn() => Gui.Run(() => {
        LineMap lines = new(Text);
        var line12 = lines.GetLineStart(11);

        Find("12:5", lines).Should().Be((line12 + 4, null));
        Find("12 : 5", lines).Should().Be((line12 + 4, null));
        Find("2:1", ThreeLines).Should().Be((6, null));
        Find("2:11", ThreeLines).Should().Be((16, null), "the column after the line's last character");
        Find("3:6", ThreeLines).Should().Be((22, null), "the end of the text");
    });

    [Fact]
    public Task RefusesALineOrAColumnOutOfRange() => Gui.Run(() => {
        Find("0", ThreeLines).Should().Be((0, "There's no line 0. Type a number from 1 to 3."));
        Find("4", ThreeLines).Should().Be((0, "There's no line 4. Type a number from 1 to 3."));
        Find("99999999999999999999", ThreeLines)
            .Should().Be((0, "There's no line 99999999999999999999. Type a number from 1 to 3."));
        Find("4:1", ThreeLines).Problem.Should().Be("There's no line 4. Type a number from 1 to 3.");
        Find("2:12", ThreeLines).Should().Be((0, "Line 2 has columns 1 to 11."));
        Find("2:0", ThreeLines).Should().Be((0, "Line 2 has columns 1 to 11."));
        Find("2:99999999999999999999", ThreeLines).Problem.Should().Be("Line 2 has columns 1 to 11.");
    });

    [Theory]
    [InlineData("abc")]
    [InlineData("12abc")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("1.5")]
    [InlineData("1 2")]
    [InlineData("12:")]
    [InlineData(":5")]
    [InlineData("1:2:3")]
    [InlineData("١٢")]
    public Task RefusesWhatIsNotANumber(string text) => Gui.Run(() =>
        Find(text, ThreeLines)
            .Should().Be((0, "Type a line number, such as 12, or a line and a column, such as 12:5."))
    );

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public Task AsksForANumberWhenTheFieldIsEmpty(string text) => Gui.Run(() =>
        Find(text, ThreeLines).Should().Be((0, "Type a line number."))
    );

    [Fact]
    public Task NamesItsFieldAfterTheLabelBeforeIt() => WithDialog((dialog, _, _) => {
        AccessibilityInfo.Of(dialog).Name.Should().Be(Title);
        dialog.FieldLabel.Label.Should().Be($"&Line number, 1 to {LineCount}:");

        var field = AccessibilityInfo.Of(dialog.Field);
        field.Name.Should().Be($"Line number, 1 to {LineCount}:", field.ToString());
        field.Role.Should().Be(AccessibleRole.Text, field.ToString());
        var msaa = MsaaReader.Read(dialog.Field.NativeHandle, ObjectId.Client);
        msaa.Name.Should().Be($"Line number, 1 to {LineCount}:");
        msaa.Role.Should().Be(MsaaReader.RoleText);
        msaa.Value.Should().Be("5", "the current line is filled in");

        var ok = MsaaReader.Read(dialog.OkButton.NativeHandle, ObjectId.Client);
        ok.Role.Should().Be(RolePushButton);
        ok.Name.Should().Be("OK");
        var cancel = (Button)dialog.FindWindow(StandardId.Cancel)!;
        MsaaReader.Read(cancel.NativeHandle, ObjectId.Client).Role.Should().Be(RolePushButton);
        MsaaReader.Read(cancel.NativeHandle, ObjectId.Client).Name.Should().Be("Cancel");
    });

    [Fact]
    public Task FillsInTheCurrentLineSelected() => WithDialog((dialog, _, _) => {
        dialog.Field.Value.Should().Be("5");
        dialog.Field.SelectionStart.Should().Be(0);
        dialog.Field.SelectionLength.Should().Be(1, "typing replaces it");
        dialog.Problem.Label.Should().BeEmpty();
    });

    [Fact]
    public Task GoesToALineAndSaysNothing() => WithDialog((dialog, announcer, wentTo) => {
        LineMap lines = new(Text);
        dialog.Field.Value = "12:5";

        dialog.TryGoTo().Should().BeTrue();

        wentTo.Should().Equal(lines.GetLineStart(11) + 4);
        announcer.Messages.Should().BeEmpty("moving the caret is what the user asked for");
        dialog.Problem.Label.Should().BeEmpty();
    });

    [Theory]
    [InlineData("301", "There's no line 301. Type a number from 1 to 300.")]
    [InlineData("twelve", "Type a line number, such as 12, or a line and a column, such as 12:5.")]
    public Task SaysWhyBesideTheFieldAndThroughTheScreenReader(string text, string problem) =>
        WithDialog((dialog, announcer, wentTo) => {
            dialog.Field.Value = text;

            dialog.TryGoTo().Should().BeFalse();

            wentTo.Should().BeEmpty();
            // Wrapped to the dialog's width.
            dialog.Problem.Label.ReplaceLineEndings(" ").Should().Be(problem);
            AccessibilityInfo.Of(dialog.Problem).Name.ReplaceLineEndings(" ").Should().Be(problem);
            announcer.Announced.Should().Equal((problem, AnnouncementPriority.Medium));
            dialog.Field.Value.Should().Be(text, "the text stays, to correct");

            // Typing again takes the problem away, until OK finds another.
            dialog.Field.Value = "12";
            dialog.Problem.Label.Should().BeEmpty();
        });

    [Fact]
    public Task OkStaysOpenOnAProblemAndClosesOnALine() => WithDialog((dialog, announcer, wentTo) => {
        dialog.Field.Value = "0";

        ClickOk(dialog);

        dialog.IsShown.Should().BeTrue("there's no line 0");
        wentTo.Should().BeEmpty();
        announcer.Messages.Should().ContainSingle();

        dialog.Field.Value = "300";
        ClickOk(dialog);

        wentTo.Should().Equal(new LineMap(Text).GetLineStart(LineCount - 1));
        dialog.IsShown.Should().BeFalse("OK closes it");
    });

    [Fact]
    public Task EnterGoesToTheLineFilledIn() => WithPage(async (frame, page) => {
        var (line, start) = LongLineOf(page);
        page.Editor.SetSelection(start + 1, start + 3);
        var enter = DialogCloser.PressWhenShown(KeyPresser.Return, DialogTimeout, Title, null);

        var went = GoToLineDialog.Ask(frame, page, new CapturingAnnouncer());

        (await enter).Should().BeTrue("the dialog was shown");
        went.Should().BeTrue();
        page.Editor.SelectionStart.Should().Be(start, $"the start of line {line + 1}, which was filled in");
        page.Editor.SelectionLength.Should().Be(0);
        page.Editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task EscapeCancelsAndLeavesTheCaret() => WithPage(async (frame, page) => {
        var (_, start) = LongLineOf(page);
        page.Editor.SetSelection(start + 1, start + 3);
        var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, DialogTimeout, Title, null);

        var went = GoToLineDialog.Ask(frame, page, new CapturingAnnouncer());

        (await escape).Should().BeTrue("the dialog was shown");
        went.Should().BeFalse();
        page.Editor.SelectionStart.Should().Be(start + 1);
        page.Editor.SelectionLength.Should().Be(2);
    });

    [Fact]
    public Task ScrollsALineOutOfViewIntoViewAndLeavesOneInViewWhereItIs() => WithPage((_, page) => {
        page.Editor.SetSelection(0, 0);
        var firstLine = page.Viewport.FirstVisibleLine;

        page.GoToPosition(page.Lines.GetLineStart(3));

        page.Viewport.FirstVisibleLine.Should().Be(firstLine, "line 4 was in view");
        page.Editor.InsertionPoint.Should().Be(page.Lines.GetLineStart(3));

        const int target = 200;
        page.GoToPosition(page.Lines.GetLineStart(target) + 2);

        page.Editor.InsertionPoint.Should().Be(page.Lines.GetLineStart(target) + 2);
        page.Editor.SelectionLength.Should().Be(0);
        var visible = page.Viewport.GetVisibleLines(page.Lines.LineCount);
        visible.Contains(target).Should().BeTrue($"line {target + 1} is in view, and {visible} is");
        visible.First.Should().BeLessThan(target, "the line is brought to the middle, not left at the top edge");
        visible.Last.Should().BeGreaterThan(target, "nor at the bottom edge");
        page.Document.IsModified.Should().BeFalse();
        page.Editor.CanUndo.Should().BeFalse();
        return Task.CompletedTask;
    });

    [Fact]
    public Task CountsTheFilesLinesWithWordWrapOn() => Gui.Run(async () => {
        Frame frame = new(null, nameof(GoToLineDialogTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            frame.ShowWithoutActivating();
            // Every line long enough to wrap, a few with a soft line break too.
            var comment = " // " + String.Join(" ", Enumerable.Range(0, 40).Select(word => $"word{word}"));
            var text = String.Join('\n', Text.Split('\n').Select((line, index) =>
                index % 10 == 0 ? line + "\v" + comment : line + comment));
            page.ShowText(text, ".cs");
            page.IsWordWrapped = true;
            var displayLines = (int)TomNativeMethods.SendMessage(page.Editor.NativeHandle, RichEdit.EmGetLineCount, 0, 0);
            displayLines.Should().BeGreaterThan(LineCount * 2, "the lines wrap");
            List<int> wentTo = [];
            using GoToLineDialog dialog = new(frame, page.Lines, 1, new CapturingAnnouncer(), page.GoToPosition);
            dialog.ShowWithoutActivating();
            dialog.FieldLabel.Label.Should().Be($"&Line number, 1 to {LineCount}:", "display lines aren't counted");

            dialog.Field.Value = "150:3";
            dialog.TryGoTo().Should().BeTrue();

            var expected = page.Lines.GetLineStart(149) + 2;
            page.Editor.InsertionPoint.Should().Be(expected);
            page.Editor.GetRange(page.Lines.GetLineStart(149), expected + 1)
                .Should().Be(text.Split('\n')[149][..3], "it's the file's line 150");
            page.Viewport.GetVisibleLines(page.Lines.LineCount).Contains(149).Should().BeTrue();

            dialog.Field.Value = "300";
            dialog.TryGoTo().Should().BeTrue();
            page.Editor.InsertionPoint.Should().Be(page.Lines.GetLineStart(LineCount - 1));
            page.Viewport.GetVisibleLines(page.Lines.LineCount).Contains(LineCount - 1).Should().BeTrue();
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task RefusesMissingArguments() => Gui.Run(() => {
        Frame frame = new(null, nameof(GoToLineDialogTests));
        try {
            LineMap lines = new("x");
            CapturingAnnouncer announcer = new();
            ((Action)(() => _ = new GoToLineDialog(frame, null!, 1, announcer, _ => { })))
                .Should().Throw<ArgumentNullException>();
            ((Action)(() => _ = new GoToLineDialog(frame, lines, 1, null!, _ => { })))
                .Should().Throw<ArgumentNullException>();
            ((Action)(() => _ = new GoToLineDialog(frame, lines, 1, announcer, null!)))
                .Should().Throw<ArgumentNullException>();
            ((Action)(() => GoToLineDialog.FindPosition(null!, lines, out _))).Should().Throw<ArgumentNullException>();
        } finally {
            frame.Destroy();
        }
    });
}
