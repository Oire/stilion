using AwesomeAssertions;
using WxKit;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// The harness's <see cref="ForegroundBlocker"/>: every top-level window of the run is one the
/// system never makes the foreground window, and a window in it still takes the focus a test gives.
/// </summary>
public sealed class ForegroundBlockerTests {
    [Fact]
    public Task TopLevelWindowsAreNeverMadeTheForegroundAndChildrenAreLeftAlone() => Gui.Run(() => {
        Frame frame = new(null, nameof(ForegroundBlockerTests));
        Dialog dialog = new(frame, nameof(ForegroundBlockerTests));
        try {
            TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);

            ForegroundBlocker.IsInstalled.Should().BeTrue("Gui.Start installs it");
            ForegroundBlocker.IsBlocked(frame.NativeHandle).Should().BeTrue();
            ForegroundBlocker.IsBlocked(dialog.NativeHandle).Should().BeTrue();
            ForegroundBlocker.IsBlocked(editor.NativeHandle).Should().BeFalse("a child is never activated itself");
        } finally {
            dialog.Destroy();
            frame.Destroy();
        }
    });

    [Fact]
    public Task AWindowInTheBackgroundStillTakesTheFocus() => Gui.Run(async () => {
        Frame frame = new(null, nameof(ForegroundBlockerTests));
        try {
            TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
            frame.ShowWithoutActivating();

            editor.SetFocus();

            await Gui.WaitUntil(() => Window.FindFocus() == editor);
        } finally {
            frame.Destroy();
        }
    });
}
