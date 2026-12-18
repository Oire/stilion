using System.Text;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Punctum.Interop.NativeMethods;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// Coloring goes through WxKit's <see cref="TextCtrl.SetStyles"/> (<see cref="TextColorizer"/>), and
/// leaves editing alone in the editor as Punctum builds it, a <c>Rich2</c> RichEdit control with
/// RichEdit's own UI Automation provider refused: the colors read back are the runs', and the text,
/// the selection, the insertion point, the scroll position, the undo history and the modified flag
/// stay as they were, with no <see cref="TextCtrl.TextChanged"/>.
/// </summary>
public sealed class ColoringLeavesEditingAloneTests {
    // COLORREFs (0x00BBGGRR) no control starts with.
    private const int Red = 0x0000C0;
    private const int Blue = 0xC00000;
    private const int Green = 0x00A000;
    private const int Gray = 0x808080;

    // "public" 0-5, "class" 7-11, "Sample" 13-18; line 2 starts at 22, "int" 26-28, "42" 38-39.
    private const string Text = "public class Sample {\n    int value = 42;\n}";

    /// <summary>
    /// <c>EM_SETSCROLLPOS</c> (<c>richedit.h</c>, <c>WM_USER + 222</c>): scrolls to the <c>POINT</c>
    /// in <c>lParam</c>, in pixels.
    /// </summary>
    private const int EmSetScrollPos = RichEdit.WmUser + 222;

    /// <summary>
    /// <c>EM_GETSCROLLPOS</c> (<c>richedit.h</c>, <c>WM_USER + 221</c>): writes how far the control
    /// is scrolled, in pixels, to the <c>POINT</c> in <c>lParam</c>.
    /// </summary>
    private const int EmGetScrollPos = RichEdit.WmUser + 221;

    private static readonly ColorRun[] Runs = [
        new(0, 6, Blue),
        new(7, 5, Blue),
        new(13, 6, Green),
        new(26, 3, Blue),
        new(38, 2, Red),
    ];

    /// <summary>
    /// Shows a frame at a fixed size with an editor built as the spike window builds its own,
    /// holding <paramref name="text"/>, with an empty undo history, the modified flag clear and the
    /// insertion point at the start, runs <paramref name="body"/> with a colorizer for it, and cleans
    /// up. Not the spike window itself: its coloring controller would color the same text, on every
    /// edit, beside the colorizer tested here.
    /// </summary>
    private static Task WithEditor(string text, Func<TextCtrl, TextColorizer, Task> body) => Gui.Run(async () => {
        Frame window = new(null, nameof(ColoringLeavesEditingAloneTests));
        try {
            window.Size = window.FromDip(new Size(600, 400));
            TextCtrl editor = new(
                window,
                style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 | TextCtrlStyle.ProcessTab
                    | TextCtrlStyle.DontWrap
            );
            UiaProviderBlocker.Attach(editor);
            window.ShowWithoutActivating();
            editor.ChangeValue(text);
            editor.EmptyUndoBuffer();
            editor.DiscardEdits();
            editor.SetSelection(0, 0);

            await body(editor, new TextColorizer(editor));
        } finally {
            window.Destroy();
        }
    });

    private static Task WithEditor(Action<TextCtrl, TextColorizer> body) => WithEditor(Text, (editor, colorizer) => {
        body(editor, colorizer);
        return Task.CompletedTask;
    });

    /// <summary>The runs, then an exception before the last one is reached.</summary>
    private static IEnumerable<ColorRun> RunsThatThrowPartway() {
        yield return Runs[0];
        yield return Runs[1];
        throw new InvalidOperationException("The runs broke.");
    }

    /// <summary>Colors <see cref="Runs"/>, then the whole text in the default color, as a load does.</summary>
    private static void ColorBoth(TextColorizer colorizer) {
        colorizer.Apply(Runs);
        colorizer.SetDefaultColor(Gray);
    }

    /// <summary>A <c>POINT</c> as the <see cref="Int64"/> <see cref="NativeMethods"/> passes it.</summary>
    private static long Point(int x, int y) => (uint)x | ((long)y << 32);

    /// <summary>How far <paramref name="editor"/> is scrolled, in pixels (<c>EM_GETSCROLLPOS</c>).</summary>
    private static (int X, int Y) ScrollPosition(TextCtrl editor) {
        long point = 0;
        NativeMethods.SendMessage(editor.NativeHandle, EmGetScrollPos, 0, ref point);
        return ((int)point, (int)(point >> 32));
    }

    private static void ShouldHaveTheRunsColors(TextColorizer colorizer) {
        foreach (var run in Runs) {
            colorizer.GetColor(run.Start).Should().Be(run.Color, $"the run at {run.Start} starts in its color");
            colorizer.GetColor(run.Start + run.Length - 1)
                .Should().Be(run.Color, $"the run at {run.Start} ends in its color");
        }
    }

    [Fact]
    public Task ColorsEachRun() => WithEditor((_, colorizer) => {
        colorizer.Apply(Runs);

        ShouldHaveTheRunsColors(colorizer);
    });

    [Fact]
    public Task ReadsTheColorsBackThroughGetStyle() => WithEditor((editor, colorizer) => {
        colorizer.Apply(Runs);

        editor.GetStyle(Runs[2].Start)!.ForegroundColor.Should().Be(TextColorizer.ToColor(Green));
        colorizer.GetColor(Runs[2].Start).Should().Be(Green);
    });

    [Fact]
    public Task RecolorsAlreadyColoredRuns() => WithEditor((_, colorizer) => {
        colorizer.Apply(Runs.Select(run => run with { Color = Gray }));

        colorizer.Apply(Runs);

        ShouldHaveTheRunsColors(colorizer);
    });

    [Fact]
    public Task SkipsEmptyRuns() => WithEditor((_, colorizer) => {
        colorizer.SetDefaultColor(Gray);

        colorizer.Apply([new ColorRun(0, 0, Red), new ColorRun(7, 5, Blue)]);

        colorizer.GetColor(0).Should().Be(Gray);
        colorizer.GetColor(7).Should().Be(Blue);
    });

    [Fact]
    public Task SetDefaultColorColorsTheTextNoRunCovers() => WithEditor((editor, colorizer) => {
        colorizer.SetDefaultColor(Gray);
        colorizer.Apply(Runs);

        colorizer.GetColor(6).Should().Be(Gray, "the blank between public and class has no run");
        colorizer.GetColor(21).Should().Be(Gray, "the line break has no run");
        colorizer.GetColor(Text.Length - 1).Should().Be(Gray, "the closing brace has no run");
        ShouldHaveTheRunsColors(colorizer);
    });

    [Fact]
    public Task SetDefaultColorRecolorsTheWholeText() => WithEditor((_, colorizer) => {
        colorizer.Apply(Runs);

        colorizer.SetDefaultColor(Gray);

        foreach (var position in new[] { 0, 7, 13, 26, 38, Text.Length - 1 }) {
            colorizer.GetColor(position).Should().Be(Gray, $"position {position} is in the default color");
        }
    });

    [Fact]
    public Task SetDefaultColorColorsAnEmptyTextWithoutError() => WithEditor(String.Empty, (editor, colorizer) => {
        colorizer.SetDefaultColor(Gray);

        editor.Value.Should().BeEmpty();
        return Task.CompletedTask;
    });

    // SetStyles reaches the text up to LastPosition, not RichEdit's final paragraph mark after it,
    // whose format text written after a final line break takes. The controller colors all written
    // text, and the spike window with no controller colors text written at the end; this test says
    // when WxKit reaches the mark, and they no longer need to.
    [Fact]
    public Task TextWrittenAfterAFinalLineBreakDoesNotTakeTheDefaultColor() =>
        WithEditor(Text + "\n", (editor, colorizer) => {
            colorizer.SetDefaultColor(Gray);
            var end = editor.LastPosition;
            editor.SetSelection(end, end);

            editor.WriteText("x");

            colorizer.GetColor(end).Should().NotBe(Gray, "the final paragraph mark kept the control's own color");
            colorizer.GetColor(end - 2).Should().Be(Gray, "the text before it has the default color");
            return Task.CompletedTask;
        });

    [Fact]
    public Task LeavesTheTextAsItWas() => WithEditor((editor, colorizer) => {
        ColorBoth(colorizer);

        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task AddsNothingToAnEmptyUndoHistory() => WithEditor((editor, colorizer) => {
        editor.CanUndo.Should().BeFalse("the baseline is an empty undo history");

        ColorBoth(colorizer);

        editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task UndoesAWrittenCharacterOnItsOwnWithoutColoring() => WithEditor((editor, _) => {
        editor.SetSelection(13, 13);
        editor.WriteText("x");
        editor.Value.Should().Be(Text.Insert(13, "x"));

        editor.Undo();

        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task AnUndoRightAfterColoringUndoesOnlyTheLastEdit() => WithEditor((editor, colorizer) => {
        editor.SetSelection(13, 13);
        editor.WriteText("x");
        editor.SetSelection(0, 0);
        editor.WriteText("y");

        ColorBoth(colorizer);
        editor.Undo();

        editor.Value.Should().Be(Text.Insert(13, "x"), "only the last edit is undone, not a color");
        editor.Undo();
        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task LeavesAClearModifiedFlagClear() => WithEditor((editor, colorizer) => {
        editor.IsModified.Should().BeFalse("the baseline is an unmodified control");

        ColorBoth(colorizer);

        editor.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task LeavesASetModifiedFlagSet() => WithEditor((editor, colorizer) => {
        editor.MarkDirty();
        editor.IsModified.Should().BeTrue("the baseline is a modified control");

        ColorBoth(colorizer);

        editor.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task LeavesTheSelectionWhereItWas() => WithEditor((editor, colorizer) => {
        editor.SetSelection(3, 30);
        var start = editor.SelectionStart;
        var length = editor.SelectionLength;
        var insertionPoint = editor.InsertionPoint;
        length.Should().Be(27, "the baseline is a selection across both lines");

        ColorBoth(colorizer);

        editor.SelectionStart.Should().Be(start);
        editor.SelectionLength.Should().Be(length);
        editor.InsertionPoint.Should().Be(insertionPoint);
    });

    // A backward selection has its caret, where a screen reader reads, at its start. The caret is
    // there only while the editor has the focus.
    [Fact]
    public Task LeavesABackwardSelectionWithItsCaretAtItsStart() => WithEditor(Text, async (editor, colorizer) => {
        // The window's own focus, which the system gives a window in the background too.
        editor.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == editor);

        editor.SetSelection(3, 30);
        NativeMethods.GetCaretPos(out var forwardCaret).Should().BeTrue();
        InteropMethods.SendMessage(editor.NativeHandle, Win32Messages.EmSetSel, 30, 3);
        NativeMethods.GetCaretPos(out var backwardCaret).Should().BeTrue();
        backwardCaret.Should().NotBe(forwardCaret, "the baseline is a selection with its caret at its start");

        ColorBoth(colorizer);

        editor.SelectionStart.Should().Be(3);
        editor.SelectionLength.Should().Be(27);
        NativeMethods.GetCaretPos(out var caret).Should().BeTrue();
        caret.Should().Be(backwardCaret, "the caret stays at the selection's start");
    });

    [Fact]
    public Task LeavesTheInsertionPointWhereItWas() => WithEditor((editor, colorizer) => {
        editor.SetSelection(27, 27);

        ColorBoth(colorizer);

        editor.InsertionPoint.Should().Be(27);
        editor.SelectionLength.Should().Be(0);
    });

    // Runs above, in and below the view, and the default color over all of it, which reaches far
    // past the view: the control stays scrolled where it was, down and to the right, half a line into
    // its first line in view, as dragging the scroll box leaves it. Unfrozen after coloring, RichEdit
    // puts that line at the top; the colorizer scrolls back.
    [Fact]
    public Task LeavesTheScrollPositionWhereItWas() {
        StringBuilder text = new();
        for (var line = 0; line < 300; line++) {
            text.Append(line == 150 ? new string('x', 400) : $"line {line}").Append('\n');
        }

        return WithEditor(text.ToString(), (editor, colorizer) => {
            // RichEdit lays lines out lazily, and scrolls no further than it has laid them out.
            InteropMethods.SendMessage(editor.NativeHandle, RichEdit.EmGetLineCount, 0, 0);
            // Lines are as tall as the font at the screen's DPI: 100 lines down tells how tall.
            InteropMethods.SendMessage(editor.NativeHandle, RichEdit.EmLineScroll, 0, 100);
            var lineHeight = ScrollPosition(editor).Y / 100;
            lineHeight.Should().BeGreaterThan(1, "the control scrolled 100 lines down");
            // 200 pixels to the right, 100 and a half lines down.
            (int X, int Y) expected = (200, (100 * lineHeight) + (lineHeight / 2));
            var target = Point(expected.X, expected.Y);
            NativeMethods.SendMessage(editor.NativeHandle, EmSetScrollPos, 0, ref target);
            var before = ScrollPosition(editor);
            before.Should().Be(
                expected,
                "the baseline is a control scrolled down and to the right, part way into a line"
            );
            var everySeventh = Enumerable.Range(0, editor.LastPosition / 7)
                .Select(index => new ColorRun(index * 7, 3, index % 2 == 0 ? Blue : Green));

            colorizer.Apply(everySeventh);
            colorizer.SetDefaultColor(Gray);

            ScrollPosition(editor).Should().Be(before);
            return Task.CompletedTask;
        });
    }

    // RichEdit sends EN_CHANGE for every color it sets, so the control would raise TextChanged once
    // per run (docs/spikes/coloring.md); SetStyles turns ENM_CHANGE off while it colors.
    [Fact]
    public Task RaisesNoTextChangedWhileColoring() => WithEditor((editor, colorizer) => {
        var count = 0;
        void Count(object? sender, CommandEventArgs e) => count++;

        editor.TextChanged += Count;
        try {
            editor.WriteText("x");
            count.Should().Be(1, "the counter sees a real edit");
            count = 0;

            ColorBoth(colorizer);

            count.Should().Be(0);

            // The event mask is put back: a real edit is heard again.
            editor.WriteText("y");
            count.Should().Be(1);
        } finally {
            editor.TextChanged -= Count;
        }
    });

    [Fact]
    public Task ColorsNothingWhenTheRunsThrow() => WithEditor((editor, colorizer) => {
        colorizer.SetDefaultColor(Gray);

        var apply = () => colorizer.Apply(RunsThatThrowPartway());

        apply.Should().Throw<InvalidOperationException>().WithMessage("The runs broke.");
        colorizer.GetColor(Runs[0].Start).Should().Be(Gray, "no run was colored");
        editor.IsModified.Should().BeFalse();
        editor.CanUndo.Should().BeFalse();
        editor.Value.Should().Be(Text);

        // The colorizer works again afterwards.
        colorizer.Apply(Runs);
        ShouldHaveTheRunsColors(colorizer);
    });

    [Fact]
    public Task ColorsNothingWhenARunIsOutsideTheText() => WithEditor((editor, colorizer) => {
        colorizer.SetDefaultColor(Gray);

        var apply = () => colorizer.Apply([Runs[0], new ColorRun(Text.Length - 1, 5, Red)]);

        apply.Should().Throw<ArgumentOutOfRangeException>();
        colorizer.GetColor(Runs[0].Start).Should().Be(Gray, "no run was colored");
        editor.IsModified.Should().BeFalse();
        editor.CanUndo.Should().BeFalse();
        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task RefusesAPlainEditControl() => Gui.Run(() => {
        Frame frame = new(null, "Plain");
        try {
            TextCtrl plain = new(frame, "plain text", style: TextCtrlStyle.MultiLine);
            frame.ShowWithoutActivating();
            TextColorizer colorizer = new(plain);

            var apply = () => colorizer.Apply(Runs.Take(1));
            var setDefault = () => colorizer.SetDefaultColor(Gray);

            apply.Should().Throw<InvalidOperationException>().WithMessage("*Rich2*");
            setDefault.Should().Throw<InvalidOperationException>().WithMessage("*Rich2*");
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task RejectsMissingOrWrongArguments() => WithEditor((_, colorizer) => {
        var noControl = () => new TextColorizer(null!);
        var noRuns = () => colorizer.Apply(null!);
        var badPosition = () => colorizer.GetColor(-1);
        var pastTheEnd = () => colorizer.GetColor(Text.Length + 1);

        noControl.Should().Throw<ArgumentNullException>();
        noRuns.Should().Throw<ArgumentNullException>();
        badPosition.Should().Throw<ArgumentOutOfRangeException>();
        pastTheEnd.Should().Throw<ArgumentOutOfRangeException>();
    });

    [Fact]
    public Task TurnsAColorRefIntoAColor() => Gui.Run(() => {
        TextColorizer.ToColor(0x00563412).Should().Be(new Color(0x12, 0x34, 0x56));
    });
}
