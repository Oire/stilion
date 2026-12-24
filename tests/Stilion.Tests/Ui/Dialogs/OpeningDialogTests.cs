using AwesomeAssertions;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// The dialog shown while a large file opens: what a screen reader finds in it, what is said by itself, the bar with and
/// without a percentage, and Escape, which is Cancel.
/// </summary>
public sealed class OpeningDialogTests {
    /// <summary>How long a modal dialog is waited for before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    private readonly CapturingAnnouncer announcer = new();

    /// <summary>Runs <paramref name="body"/> with the dialog shown over a frame, both destroyed after it.</summary>
    private Task WithDialog(int? percent, Func<OpeningDialog, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(OpeningDialogTests));
        try {
            frame.ShowWithoutActivating();
            using OpeningDialog dialog = new(frame, "dump.sql", percent, announcer);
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
        announcer.Messages.Should().BeEmpty("the screen reader reads the title as the dialog opens");
        return Task.CompletedTask;
    });

    [Fact]
    public Task EachQuarterIsSaidOnceAndTheFocusStays() => WithDialog(10, dialog => {
        for (var percent = 10; percent <= 100; percent++) {
            dialog.Report(percent);
        }

        dialog.Report(100);

        announcer.Messages.Should().Equal("25% done.", "50% done.", "75% done.");
        dialog.CancelButton.HasFocus.Should().BeTrue();
        return Task.CompletedTask;
    });

    // Opened at 60%, it has nothing to say of the half before it.
    [Fact]
    public Task WhatWasPastAsItOpenedIsntSaid() => WithDialog(60, dialog => {
        dialog.Report(61);
        announcer.Messages.Should().BeEmpty();

        dialog.Report(80);
        announcer.Messages.Should().Equal("80% done.");
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithNoPercentageTheBarMovesAndNothingIsSaid() => WithDialog(null, async dialog => {
        dialog.IsIndeterminate.Should().BeTrue();
        IsMarquee(dialog).Should().BeTrue();
        Bar(dialog).Role.Should().Be(MsaaReader.RoleProgressBar);
        Bar(dialog).Name.Should().Be("Progress:");

        dialog.Report(40);
        dialog.IsIndeterminate.Should().BeFalse();
        IsMarquee(dialog).Should().BeFalse();
        Bar(dialog).Value.Should().Be("40%");
        announcer.Messages.Should().Equal("40% done.");

        // For a moment only, it stays as it is: decoding most files takes no longer.
        dialog.Report(null);
        dialog.IsIndeterminate.Should().BeTrue();
        IsMarquee(dialog).Should().BeFalse();
        await Gui.WaitUntil(() => IsMarquee(dialog));

        // Where it was before.
        dialog.Report(40);
        IsMarquee(dialog).Should().BeFalse();
        Bar(dialog).Value.Should().Be("40%");
        announcer.Messages.Should().ContainSingle();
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
            using OpeningDialog dialog = new(frame, "dump.sql", null, announcer);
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
