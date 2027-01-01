using AwesomeAssertions;

namespace Oire.Stilion.Tests;

/// <summary>The bound on the GUI thread itself, tried on a thread that waits for a message, as one in a menu's loop does.</summary>
public sealed class GuiThreadGuardTests {
    [Fact]
    public async Task AGuiThreadThatStoppedTakingWorkIsWokenAndTheTestFails() {
        TaskCompletionSource<bool> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        WxKit.Application.Post(() => {
            // A loop of its own, as a menu's: it takes messages, and nothing Application.Post gives the thread. Only the
            // guard's, which is no window's, ends it.
            var message = new long[6];
            do {
                Ui.NativeMethods.GetMessage(message, 0, 0, 0);
                Ui.NativeMethods.DispatchMessage(message);
            } while (message[0] != 0 || (int)message[1] != 0);

            done.SetResult(true);
        });

        var watching = () => GuiThreadGuard.Watch(done.Task, TimeSpan.FromSeconds(1));

        await watching.Should().ThrowAsync<TimeoutException>().WithMessage("*took no work for 1 seconds*In a menu: False*It went on*");
        (await Gui.Run(() => 5)).Should().Be(5, "the thread takes work again");
    }

    // Nobody closes it, as when whoever should had given up before it came.
    [Fact]
    public async Task ADialogNobodyClosesIsClosedAndTheTestFails() {
        TaskCompletionSource<bool> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        WxKit.Application.Post(() => {
            WxKit.MessageBox.Show("Nobody reads it.");
            done.SetResult(true);
        });

        var watching = () => GuiThreadGuard.Watch(done.Task, TimeSpan.FromSeconds(1));

        await watching.Should().ThrowAsync<TimeoutException>().WithMessage("*took no work for 1 seconds*It went on*");
    }

    [Fact]
    public async Task WorkThatEndsGivesItsResultOrItsFailure() {
        (await GuiThreadGuard.Watch(Task.FromResult(5), TimeSpan.FromSeconds(1))).Should().Be(5);

        var failing = () => GuiThreadGuard.Watch(Task.FromException<int>(new InvalidDataException("the body's own")), TimeSpan.FromSeconds(1));

        await failing.Should().ThrowAsync<InvalidDataException>().WithMessage("the body's own");
    }
}
