using System.Diagnostics;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using WxKit;

namespace Oire.Stilion.Documents;

/// <summary>
/// One file being opened, as the user waits for it: how far it has come, the dialog that shows it once it takes long
/// (<see cref="OpeningDialog"/>), and whether the user canceled there. <see cref="FileOpenings.Start"/> makes it.
/// </summary>
/// <remarks>
/// <para>
/// A file is read, then decoded, then put into its editor, and only the first and the last can tell how far they are. One
/// percentage stands for all of it: reading gets the share of the time it takes next to what the rest is known to take for
/// a file of this size (<see cref="OpeningCost"/>), whether the file comes from a fast disk or a slow network. While it's
/// decoded, and before anything arrives, there is none.
/// </para>
/// <para>
/// Whoever opens the file closes the dialog before anything else is shown, and awaits that (<see cref="CloseAsync"/>):
/// it goes on in the same turn of the event loop as the window comes back, so a screen reader finds the focus where it
/// ends.
/// </para>
/// <para>Every member must be called on the GUI thread, but for <see cref="Token"/>.</para>
/// </remarks>
internal sealed class FileOpening: IDisposable {
    private readonly FileOpenings openings;
    private readonly Func<bool>? isWanted;
    private readonly CancellationTokenSource stopping;
    private readonly Stopwatch clock = new();

    /// <summary>Ends the wait for the dialog's time; null while nothing waits for it.</summary>
    private CancellationTokenSource? waiting;

    private OpeningDialog? dialog;

    /// <summary>Completes, going on at once, when the dialog shown is gone; null while there's none.</summary>
    private TaskCompletionSource? closing;

    private bool isReading;

    /// <summary>How long the file is expected to take once it's read.</summary>
    private TimeSpan rest;

    /// <summary>The percentage reading ended at.</summary>
    private int percentRead;

    internal FileOpening(FileOpenings openings, string name, Func<bool>? isWanted) {
        this.openings = openings;
        this.isWanted = isWanted;
        Name = name;
        stopping = CancellationTokenSource.CreateLinkedTokenSource(openings.Parent.DisposedToken);
        Token = stopping.Token;
    }

    /// <summary>The file's name.</summary>
    public string Name { get; }

    /// <summary>Canceled once the user canceled in the dialog, or the window went away.</summary>
    public CancellationToken Token { get; }

    /// <summary>Whether the user canceled in the dialog. The focus is back where it was by then.</summary>
    public bool IsCanceled { get; private set; }

    /// <summary>
    /// What had the focus before the dialog last shown, null when none was: the window may have none as the dialog closes,
    /// as when the user went to another application meanwhile.
    /// </summary>
    public Window? FocusedBefore { get; private set; }

    /// <summary>How far the opening has come, in percent; null while nobody can know.</summary>
    public int? Percent { get; private set; }

    /// <summary>The dialog, while it's shown.</summary>
    internal OpeningDialog? Dialog => dialog;

    /// <summary>
    /// What to tell how many bytes of the file, of <paramref name="size"/>, have come. From then on, reading is what
    /// takes the time, until <see cref="EndReading"/>.
    /// </summary>
    public IProgress<long> StartReading(long size) {
        rest = OpeningCost.Of(size).Time;
        isReading = true;
        return new Progress<long>(count => {
            // One may still come once the file is read.
            if (isReading && size > 0) {
                percentRead = PercentOf(clock.Elapsed, Math.Min(1, (double)count / size), rest);
                Report(percentRead);
            }
        });
    }

    /// <summary>The file is read; how long it takes to decode, nobody can know.</summary>
    public void EndReading() {
        isReading = false;
        Report(null);
    }

    /// <summary><paramref name="share"/> of the text, from 0 to 1, is in the editor.</summary>
    public void ReportShown(double share) => Report(percentRead + (int)((100 - percentRead) * share));

    /// <summary>
    /// (Re)starts the wait for the dialog's time: as the opening begins, and after a question (<see cref="CloseAsync"/>).
    /// </summary>
    public void Resume() {
        clock.Restart();
        waiting = new CancellationTokenSource();
        _ = ShowWhenSlowAsync(waiting.Token);
    }

    /// <summary>
    /// Closes the dialog, if it's shown, and keeps it from showing until <see cref="Resume"/>: the file is open, it can't be
    /// opened, or the user is to be asked something.
    /// </summary>
    public Task CloseAsync() {
        waiting?.Cancel();
        waiting?.Dispose();
        waiting = null;
        dialog?.Finish();
        return closing?.Task ?? Task.CompletedTask;
    }

    /// <summary>Ends it. The dialog must be closed by then.</summary>
    public void Dispose() {
        _ = CloseAsync();
        stopping.Dispose();
    }

    /// <summary>
    /// How far the opening of a file has come, in percent, when <paramref name="share"/> of it was read in
    /// <paramref name="elapsed"/>, and what comes after is expected to take <paramref name="rest"/>.
    /// </summary>
    internal static int PercentOf(TimeSpan elapsed, double share, TimeSpan rest) =>
        share <= 0 || elapsed <= TimeSpan.Zero ? 0 : (int)Math.Round(100 * (elapsed / ((elapsed / share) + rest)));

    private void Report(int? percent) {
        Percent = percent;
        dialog?.Report(percent);
    }

    private async Task ShowWhenSlowAsync(CancellationToken token) {
        const ConfigureAwaitOptions Quietly = ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext;
        await Task.Delay(openings.Delay, token).ConfigureAwait(Quietly);
        while (!token.IsCancellationRequested && openings.Shown?.closing is { } other) {
            await other.Task.WaitAsync(token).ConfigureAwait(Quietly);
            // The file whose dialog that was goes on first.
            await Task.Yield();
        }

        if (token.IsCancellationRequested || openings.Parent.IsDisposed || isWanted?.Invoke() == false) {
            return;
        }

        FocusedBefore = MainWindow.FindFocusToGiveBack();
        TaskCompletionSource closed = new();
        closing = closed;
        openings.Shown = this;
        openings.NoteShowing();
        try {
            if (ShowUntilClosed() || openings.Parent.IsDisposed) {
                return;
            }

            IsCanceled = true;
            openings.GiveFocusBack(FocusedBefore);
            stopping.Cancel();
        } finally {
            // What waits for it goes on now, in this turn.
            closed.SetResult();
            openings.NoteClosed();
        }
    }

    /// <summary>Shows the dialog until it closes.</summary>
    /// <returns>Whether <see cref="CloseAsync"/> closed it, rather than the user, or the window as it went.</returns>
    private bool ShowUntilClosed() {
        try {
            using OpeningDialog shown = new(openings.Parent, Name, Percent);
            dialog = shown;
            return openings.ShowDialog(shown) == StandardId.Ok;
        } finally {
            dialog = null;
            closing = null;
            openings.Shown = null;
        }
    }
}
