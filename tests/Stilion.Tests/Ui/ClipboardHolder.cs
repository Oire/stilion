using AwesomeAssertions;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Keeps the clipboard open from a thread of its own, with no window, as another program would, until
/// <see cref="Dispose"/> or for the time given. It changes nothing on it.
/// </summary>
internal sealed class ClipboardHolder: IDisposable {
    private readonly ManualResetEventSlim isDone = new();
    private readonly Task<bool> holding;

    /// <summary>Opens the clipboard, and lets it go after <paramref name="time"/> when one is given.</summary>
    public ClipboardHolder(TimeSpan? time = null) {
        using ManualResetEventSlim isHeld = new();
        var isOpen = false;
        holding = Task.Factory.StartNew(
            () => {
                for (var tries = 0; !isOpen && tries < 100; tries++) {
                    isOpen = NativeMethods.OpenClipboard(0);
                    if (!isOpen) {
                        Thread.Sleep(20);
                    }
                }

                isHeld.Set();
                isDone.Wait(time ?? Gui.Timeout);
                // On the thread that opened it.
                return isOpen && NativeMethods.CloseClipboard();
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );
        isHeld.Wait();
        isOpen.Should().BeTrue("no other program has the clipboard open");
    }

    /// <summary>Lets the clipboard go.</summary>
    public void Dispose() {
        isDone.Set();
        holding.GetAwaiter().GetResult().Should().BeTrue("the clipboard was held meanwhile");
        isDone.Dispose();
    }
}
