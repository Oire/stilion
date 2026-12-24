namespace Oire.Stilion.Utils;

/// <summary>Work off the GUI thread that whoever waits for it can leave behind.</summary>
internal static class BackgroundWork {
    /// <summary>
    /// Runs <paramref name="work"/> on a thread pool thread, and stops waiting for it as soon as <paramref name="token"/> is
    /// canceled, whether it can stop or not, as decoding a file can't.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="token"/> was canceled.</exception>
    public static async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken token) {
        ArgumentNullException.ThrowIfNull(work);

        var running = Task.Run(work, token);
        try {
            return await running.WaitAsync(token);
        } catch (OperationCanceledException) {
            // Nobody hears of its failure any more: it isn't one nobody noticed.
            _ = running.ContinueWith(static task => task.Exception, TaskScheduler.Default);
            throw;
        }
    }
}
