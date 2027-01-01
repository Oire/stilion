using AwesomeAssertions;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// The dialog shown while a large file opens: what a screen reader finds in it, that the bar, whose progress is its to read,
/// tells of each step as any program's does, with and without a percentage, and Escape, which is Cancel. That Stilion says
/// nothing of it is <see cref="Documents.LargeFileOpeningTests"/>'s.
/// </summary>
public sealed class OpeningDialogTests {
    /// <summary>How long a modal dialog is waited for before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Runs <paramref name="body"/> with the dialog shown over a frame, both destroyed after it.</summary>
    private Task WithDialog(int? percent, Func<OpeningDialog, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(OpeningDialogTests));
        try {
            frame.ShowWithoutActivating();
            using OpeningDialog dialog = new(frame, "dump.sql", percent);
            dialog.ShowWithoutActivating();
            await body(dialog);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>Whether Windows moves the bar by itself, as it does with no percentage (<c>PBS_MARQUEE</c>, <c>CommCtrl.h</c>).</summary>
    private static bool IsMarquee(OpeningDialog dialog) {
        const int GwlStyle = -16;
        const nint Marquee = 0x08;
        return (InteropMethods.GetWindowLongPtr(dialog.Progress.NativeHandle, GwlStyle) & Marquee) != 0;
    }

    private static MsaaObject Bar(OpeningDialog dialog) => MsaaReader.Read(dialog.Progress.NativeHandle, ObjectId.Client);

    [Fact]
    public Task AScreenReaderFindsTheFileTheBarAndCancelWhichHasTheFocus() => WithDialog(30, dialog => {
        AccessibilityInfo.Of(dialog).Name.Should().Be("Opening dump.sql");
        var bar = Bar(dialog);
        bar.Role.Should().Be(MsaaReader.RoleProgressBar);
        bar.Name.Should().Be("Progress:");
        bar.Value.Should().Be("30%");
        MsaaChecker.ShouldBe(dialog.CancelButton, MsaaReader.RolePushButton, "Cancel");
        dialog.CancelButton.HasFocus.Should().BeTrue();
        return Task.CompletedTask;
    });

    /// <summary>The values a screen reader was told of, for the bar of <paramref name="dialog"/> while <paramref name="act"/> runs.</summary>
    private static async Task<int> CountValueChanges(OpeningDialog dialog, Action act) {
        using WinEventRecorder recorder = new(dialog.Progress.NativeHandle);
        act();
        await Task.Delay(50);
        return recorder.Events.Count(static recorded => recorded.EventType == WinEvent.ObjectValueChange);
    }

    [Fact]
    public Task EachStepIsToldOnceAndTheFocusStays() => WithDialog(10, async dialog => {
        var changes = await CountValueChanges(dialog, () => {
            for (var percent = 10; percent <= 100; percent++) {
                // As the pieces of a file come, several to a percent.
                dialog.Report(percent);
                dialog.Report(percent);
            }
        });

        changes.Should().Be(90, "10% was there already");
        Bar(dialog).Value.Should().Be("100%");
        dialog.CancelButton.HasFocus.Should().BeTrue();
    });

    // From another thread, which the GUI thread answers in between, as it answers another program.
    [Fact]
    public async Task AScreenReaderReadsEachStep() {
        using ProgressReader reader = new();
        await WithDialog(null, async dialog => {
            await Task.Delay(50);
            foreach (var percent in (int?[])[20, 40, 60, null, 80, 90]) {
                dialog.Report(percent);
                // However long the reader's thread waits for its turn.
                await Gui.WaitUntil(() => percent is null || reader.Readings.Any(reading => reading.Value == $"{percent}%"));
            }

            await Task.Delay(50);
        });

        // Windows tells twice as the bar begins to have a percentage, and once as it shows, which may be read only then.
        var read = reader.Readings.SkipWhile(static reading => reading.Value != "20%").ToList();
        read.Select(static reading => reading.Value).Distinct().Should().Equal("20%", "40%", "60%", "80%", "90%");
        read.Count.Should().BeLessThanOrEqualTo(7);
        read.Should().OnlyContain(static reading => reading.Name == "Progress:");
    }

    [Fact]
    public Task WithoutAPercentageTheBarMovesUntilThereIsOne() => WithDialog(null, async dialog => {
        dialog.IsIndeterminate.Should().BeTrue();
        IsMarquee(dialog).Should().BeTrue();
        Bar(dialog).Role.Should().Be(MsaaReader.RoleProgressBar);
        Bar(dialog).Name.Should().Be("Progress:");
        (await CountValueChanges(dialog, static () => { })).Should().Be(0, "there's no value to read");

        dialog.Report(40);
        dialog.IsIndeterminate.Should().BeFalse();
        IsMarquee(dialog).Should().BeFalse();
        Bar(dialog).Value.Should().Be("40%");

        // While the file is decoded: the bar would tell of 0% if it moved again.
        (await CountValueChanges(dialog, () => dialog.Report(null))).Should().Be(0);
        IsMarquee(dialog).Should().BeFalse();
        Bar(dialog).Value.Should().Be("40%");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task EscapeIsCancelAndTheOpeningsEndIsNot(bool isEscape) => Gui.Run(async () => {
        Frame frame = new(null, nameof(OpeningDialogTests));
        try {
            frame.ShowWithoutActivating();
            // Before the dialog is made: only a window that comes later counts.
            var press = isEscape
                ? DialogCloser.PressWhenShown(KeyPresser.Escape, DialogTimeout, "Opening dump.sql", null)
                : Task.FromResult(true);
            using OpeningDialog dialog = new(frame, "dump.sql", null);
            if (!isEscape) {
                Application.Post(dialog.Finish);
            }

            dialog.ShowModal().Should().Be(isEscape ? StandardId.Cancel : StandardId.Ok);

            (await press).Should().BeTrue();
        } finally {
            frame.Destroy();
        }
    });
}
