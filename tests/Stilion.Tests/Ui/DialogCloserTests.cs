using AwesomeAssertions;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// A dialog that is slow, or keeps the key, fails its own test: <see cref="DialogCloser"/> closes it all the same, so the GUI
/// thread is free for the tests after.
/// </summary>
public sealed class DialogCloserTests {
    private const string Title = "Slow to come";

    private static readonly TimeSpan Briefly = TimeSpan.FromMilliseconds(100);

    private static Task<bool> PressEscape(TimeSpan timeout) => DialogCloser.PressWhenShown(KeyPresser.Escape, timeout, Title, null);

    // As Windows' font dialog on a busy computer, whose thread takes nothing until it shows.
    [Fact]
    public Task ADialogThatComesTooLateIsClosed() => Gui.Run(async () => {
        var closing = PressEscape(Briefly);
        Thread.Sleep(5 * Briefly);

        MessageBox.Show("Here at last.", Title);

        (await closing).Should().BeFalse("it came after its time");
    });

    [Fact]
    public Task ADialogTheKeyDoesntCloseIsClosed() => Gui.Run(async () => {
        var closing = DialogCloser.PressWhenShown('X', 5 * Briefly, Title, null);

        MessageBox.Show("X closes nothing here.", Title);

        (await closing).Should().BeFalse();
    });

    [Fact]
    public Task NoDialogAtAllIsntWaitedForLonger() => Gui.Run(async () =>
        (await PressEscape(Briefly).WaitAsync(TimeSpan.FromSeconds(5))).Should().BeFalse());

    [Fact]
    public Task AKeyTheDialogLostIsPressedAgain() => Gui.Run(async () => {
        Frame frame = new(null, nameof(DialogCloserTests));
        try {
            frame.ShowWithoutActivating();
            var closing = PressEscape(TimeSpan.FromSeconds(5));
            using Dialog dialog = new(frame, Title);
            _ = new Button(dialog, "Cancel", StandardId.Cancel);
            var presses = 0;
            dialog.CharHook += (_, e) => {
                // The first one goes nowhere.
                if (++presses > 1) {
                    e.Skip();
                }
            };

            dialog.ShowModal().Should().Be(StandardId.Cancel);

            (await closing).Should().BeTrue();
            presses.Should().Be(2);
        } finally {
            frame.Destroy();
        }
    });
}
