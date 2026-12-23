namespace Oire.Stilion.Utils;

/// <summary>
/// Work that runs one piece after the other: each piece given to <see cref="Run"/> starts once the
/// ones given before it are done, whether they worked or failed, back on the thread that gave it
/// (the GUI thread's context). Call it on one thread, the GUI thread.
/// </summary>
internal sealed class SerialTasks {
    /// <summary>Runs each piece after the one before, the first after <paramref name="first"/>.</summary>
    /// <param name="first">What the first piece waits for; nothing when null.</param>
    public SerialTasks(Task? first = null) => Current = first ?? Task.CompletedTask;

    /// <summary>The last piece given, which completes once every piece given so far is done.</summary>
    public Task Current { get; private set; }

    /// <summary>Runs <paramref name="work"/> once the pieces given before it are done.</summary>
    /// <returns>A task that completes once <paramref name="work"/> is done, failing as it does.</returns>
    public Task Run(Func<Task> work) {
        ArgumentNullException.ThrowIfNull(work);

        var next = RunAfterAsync(Current, work);
        Current = next;
        return next;
    }

    private static async Task RunAfterAsync(Task previous, Func<Task> work) {
        // What failed before failed there, and its own piece's caller heard of it.
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        await work();
    }
}
