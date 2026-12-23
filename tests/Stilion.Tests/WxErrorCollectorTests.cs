using AwesomeAssertions;
using Oire.Stilion.Tests.Ui;
using WxKit;

namespace Oire.Stilion.Tests;

/// <summary>
/// The clipboard held by another program, which wxWidgets logs as an error: no dialog of its own keeps the GUI thread.
/// It uses the clipboard, but changes nothing on it.
/// </summary>
public sealed class WxErrorCollectorTests {
    [Fact]
    public Task AClipboardHeldByAnotherProgramShowsNoDialog() => Gui.Run(async () => {
        WxErrorCollector.Take();
        using ManualResetEventSlim isHeld = new();
        using ManualResetEventSlim isDone = new();
        var holder = Task.Run(() => {
            // As another program would: a thread has it open, with no window.
            var isOpen = false;
            for (var tries = 0; !isOpen && tries < 100; tries++) {
                isOpen = NativeMethods.OpenClipboard(0);
                if (!isOpen) {
                    Thread.Sleep(20);
                }
            }

            isHeld.Set();
            isDone.Wait(Gui.Timeout);
            return isOpen && NativeMethods.CloseClipboard();
        });
        isHeld.Wait(TestClipboard.Timeout).Should().BeTrue();

        var isSet = Clipboard.SetText("never there");

        isDone.Set();
        (await holder).Should().BeTrue("the clipboard was held meanwhile");
        isSet.Should().BeFalse();
        // wxWidgets shows its dialog at the next idle time, and it would keep this from ending.
        await Task.Delay(300);
        WxErrorCollector.Take().Should().NotBeEmpty("wxWidgets logged an error, which it would have shown");
        WxErrorCollector.Take().Should().BeEmpty();
    });
}
