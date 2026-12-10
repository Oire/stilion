using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Ui;
using WxKit;

namespace Oire.Punctum.Tests.Coloring;

public sealed class TomColorizerTests {
    // COLORREFs (0x00BBGGRR) no control starts with.
    private const int Red = 0x0000C0;
    private const int Blue = 0xC00000;
    private const int Green = 0x00A000;
    private const int Gray = 0x808080;

    // "public" 0-5, "class" 7-11, "Sample" 13-18; line 2 starts at 22, "int" 26-28, "42" 38-39.
    private const string Text = "public class Sample {\n    int value = 42;\n}";

    private static readonly ColorRun[] Runs = [
        new(0, 6, Blue),
        new(7, 5, Blue),
        new(13, 6, Green),
        new(26, 3, Blue),
        new(38, 2, Red),
    ];

    /// <summary>
    /// Shows a spike window holding <see cref="Text"/>, with an empty undo history and the modified
    /// flag clear, attaches a colorizer to its editor, runs <paramref name="body"/>, and cleans up.
    /// </summary>
    private static Task WithColorizer(Action<TextCtrl, TomColorizer> body) => Gui.Run(() => {
        SpikeWindow window = new();
        try {
            window.Show();
            var editor = window.Editor;
            editor.ChangeValue(Text);
            editor.EmptyUndoBuffer();
            editor.DiscardEdits();
            editor.SetSelection(0, 0);

            using var colorizer = TomColorizer.Attach(editor);
            body(editor, colorizer);
        } finally {
            window.Destroy();
        }
    });

    /// <summary>The runs, then an exception before the last one is reached.</summary>
    private static IEnumerable<ColorRun> RunsThatThrowPartway() {
        yield return Runs[0];
        yield return Runs[1];
        throw new InvalidOperationException("The runs broke.");
    }

    private static void ShouldHaveTheRunsColors(TomColorizer colorizer) {
        foreach (var run in Runs) {
            colorizer.GetColor(run.Start).Should().Be(run.Color, $"the run at {run.Start} starts in its color");
            colorizer.GetColor(run.Start + run.Length - 1).Should().Be(run.Color, $"the run at {run.Start} ends in its color");
        }
    }

    [Fact]
    public Task ColorsEachRun() => WithColorizer((_, colorizer) => {
        colorizer.Apply(Runs);

        ShouldHaveTheRunsColors(colorizer);
    });

    [Fact]
    public Task RecolorsAlreadyColoredRuns() => WithColorizer((_, colorizer) => {
        colorizer.Apply(Runs.Select(run => run with { Color = Gray }));

        colorizer.Apply(Runs);

        ShouldHaveTheRunsColors(colorizer);
    });

    [Fact]
    public Task LeavesTheTextAsItWas() => WithColorizer((editor, colorizer) => {
        colorizer.Apply(Runs);

        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task SkipsEmptyRuns() => WithColorizer((_, colorizer) => {
        colorizer.SetDefaultColor(Gray);

        colorizer.Apply([new ColorRun(0, 0, Red), new ColorRun(7, 5, Blue)]);

        colorizer.GetColor(0).Should().Be(Gray);
        colorizer.GetColor(7).Should().Be(Blue);
    });

    [Fact]
    public Task SetDefaultColorColorsTheTextNoRunCovers() => WithColorizer((editor, colorizer) => {
        colorizer.SetDefaultColor(Gray);
        colorizer.Apply(Runs);

        colorizer.GetColor(6).Should().Be(Gray, "the blank between public and class has no run");
        colorizer.GetColor(21).Should().Be(Gray, "the line break has no run");
        colorizer.GetColor(Text.Length - 1).Should().Be(Gray, "the closing brace has no run");
        ShouldHaveTheRunsColors(colorizer);
        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task SetDefaultColorRecolorsTheWholeText() => WithColorizer((_, colorizer) => {
        colorizer.Apply(Runs);

        colorizer.SetDefaultColor(Gray);

        foreach (var position in new[] { 0, 7, 13, 26, 38, Text.Length - 1 }) {
            colorizer.GetColor(position).Should().Be(Gray, $"position {position} is in the default color");
        }
    });

    [Fact]
    public Task AddsNothingToAnEmptyUndoHistory() => WithColorizer((editor, colorizer) => {
        editor.CanUndo.Should().BeFalse("the baseline is an empty undo history");

        colorizer.Apply(Runs);
        colorizer.SetDefaultColor(Gray);

        editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task LeavesAClearModifiedFlagClear() => WithColorizer((editor, colorizer) => {
        editor.IsModified.Should().BeFalse("the baseline is an unmodified control");

        colorizer.Apply(Runs);
        colorizer.SetDefaultColor(Gray);

        editor.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task LeavesASetModifiedFlagSet() => WithColorizer((editor, colorizer) => {
        editor.MarkDirty();
        editor.IsModified.Should().BeTrue("the baseline is a modified control");

        colorizer.Apply(Runs);
        colorizer.SetDefaultColor(Gray);

        editor.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task UndoesAWrittenCharacterOnItsOwnWithoutColoring() => WithColorizer((editor, _) => {
        editor.SetSelection(13, 13);
        editor.WriteText("x");
        editor.Value.Should().Be(Text.Insert(13, "x"));

        editor.Undo();

        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task UndoesOnlyTheWrittenCharacterAfterColoring() => WithColorizer((editor, colorizer) => {
        editor.SetSelection(13, 13);
        editor.WriteText("x");

        colorizer.Apply(Runs);
        colorizer.SetDefaultColor(Gray);
        editor.Undo();

        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task LeavesTheSelectionWhereItWas() => WithColorizer((editor, colorizer) => {
        editor.SetSelection(3, 30);
        var start = editor.SelectionStart;
        var length = editor.SelectionLength;
        var insertionPoint = editor.InsertionPoint;
        length.Should().Be(27, "the baseline is a selection across both lines");

        colorizer.Apply(Runs);
        colorizer.SetDefaultColor(Gray);

        editor.SelectionStart.Should().Be(start);
        editor.SelectionLength.Should().Be(length);
        editor.InsertionPoint.Should().Be(insertionPoint);
    });

    [Fact]
    public Task LeavesTheInsertionPointWhereItWas() => WithColorizer((editor, colorizer) => {
        editor.SetSelection(27, 27);

        colorizer.Apply(Runs);
        colorizer.SetDefaultColor(Gray);

        editor.InsertionPoint.Should().Be(27);
        editor.SelectionLength.Should().Be(0);
    });

    // RichEdit sends EN_CHANGE for every color TOM sets, so the control would raise TextChanged
    // once per run (docs/spikes/coloring.md). The colorizer turns ENM_CHANGE off while coloring.
    [Fact]
    public Task RaisesNoTextChangedWhileColoring() => WithColorizer((editor, colorizer) => {
        var count = 0;
        void Count(object? sender, CommandEventArgs e) => count++;

        editor.TextChanged += Count;
        try {
            editor.WriteText("x");
            count.Should().Be(1, "the counter sees a real edit");
            count = 0;

            colorizer.Apply(Runs);
            colorizer.SetDefaultColor(Gray);

            count.Should().Be(0);
            colorizer.IsColoring.Should().BeFalse();

            // The event mask is put back: a real edit is heard again.
            editor.WriteText("y");
            count.Should().Be(1);
        } finally {
            editor.TextChanged -= Count;
        }
    });

    [Fact]
    public Task IsColoringOnlyWhileColoring() => WithColorizer((_, colorizer) => {
        List<bool> seen = [];
        IEnumerable<ColorRun> Watched() {
            foreach (var run in Runs) {
                seen.Add(colorizer.IsColoring);
                yield return run;
            }
        }

        colorizer.IsColoring.Should().BeFalse();

        colorizer.Apply(Watched());

        seen.Should().HaveCount(Runs.Length).And.OnlyContain(coloring => coloring);
        colorizer.IsColoring.Should().BeFalse();
    });

    [Fact]
    public Task IsNotColoringAfterTheRunsThrow() => WithColorizer((_, colorizer) => {
        var apply = () => colorizer.Apply(RunsThatThrowPartway());

        apply.Should().Throw<InvalidOperationException>();

        colorizer.IsColoring.Should().BeFalse();
    });

    [Fact]
    public Task IsNotFrozenOutsideColoring() => WithColorizer((editor, colorizer) => {
        colorizer.IsFrozen.Should().BeFalse();

        colorizer.Apply(Runs);

        colorizer.IsFrozen.Should().BeFalse();
        editor.IsFrozen.Should().BeFalse();
    });

    [Fact]
    public Task PutsEverythingBackWhenTheRunsThrow() => WithColorizer((editor, colorizer) => {
        var apply = () => colorizer.Apply(RunsThatThrowPartway());

        apply.Should().Throw<InvalidOperationException>().WithMessage("The runs broke.");

        colorizer.IsFrozen.Should().BeFalse("the document is unfrozen");
        editor.IsFrozen.Should().BeFalse();
        editor.IsModified.Should().BeFalse("the modified flag is restored");
        editor.CanUndo.Should().BeFalse("no color went into the undo history");
        editor.Value.Should().Be(Text);
        colorizer.GetColor(Runs[0].Start).Should().Be(Runs[0].Color, "the runs before the failure are colored");

        // Undo collection was resumed: a written character goes into the history, and undoes on its own.
        // The event mask was put back: the edit raises TextChanged.
        var changes = 0;
        void Count(object? sender, CommandEventArgs e) => changes++;
        editor.TextChanged += Count;
        editor.SetSelection(13, 13);
        editor.WriteText("x");
        editor.TextChanged -= Count;
        changes.Should().Be(1, "ENM_CHANGE is back on");
        editor.CanUndo.Should().BeTrue();
        editor.Undo();
        editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task AttachToAPlainEditControlNamesTheFailingStep() => Gui.Run(() => {
        Frame frame = new(null, "Plain");
        try {
            TextCtrl plain = new(frame, "plain text", style: TextCtrlStyle.MultiLine);
            frame.Show();

            var attach = () => TomColorizer.Attach(plain);

            attach.Should().Throw<InvalidOperationException>().WithMessage("*EM_GETOLEINTERFACE*");
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task AttachRejectsNull() => Gui.Run(() => {
        var attach = () => TomColorizer.Attach(null!);

        attach.Should().Throw<ArgumentNullException>();
    });

    [Fact]
    public Task ApplyRejectsBadArguments() => WithColorizer((_, colorizer) => {
        var noRuns = () => colorizer.Apply(null!);
        var badPosition = () => colorizer.GetColor(-1);

        noRuns.Should().Throw<ArgumentNullException>();
        badPosition.Should().Throw<ArgumentOutOfRangeException>();
        colorizer.IsFrozen.Should().BeFalse();
    });

    [Fact]
    public Task ThrowsOnceDisposed() => WithColorizer((editor, _) => {
        var colorizer = TomColorizer.Attach(editor);
        colorizer.Dispose();
        colorizer.Dispose();

        var apply = () => colorizer.Apply(Runs);
        var setDefault = () => colorizer.SetDefaultColor(Gray);
        var getColor = () => colorizer.GetColor(0);

        apply.Should().Throw<ObjectDisposedException>();
        setDefault.Should().Throw<ObjectDisposedException>();
        getColor.Should().Throw<ObjectDisposedException>();
    });
}
