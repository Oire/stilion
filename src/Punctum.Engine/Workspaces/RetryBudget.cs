namespace Oire.Punctum.Engine.Workspaces;

/// <summary>
/// The waits one operation may make before trying again, in order, and how many it made: shared by
/// every step of the operation, so the steps together wait no longer than the delays add up to.
/// </summary>
/// <param name="delays">The waits, in order.</param>
/// <param name="delay">
/// How a wait is made: <see cref="Task.Delay(TimeSpan, CancellationToken)"/>, or a test's own.
/// </param>
internal sealed class RetryBudget(IReadOnlyList<TimeSpan> delays, Func<TimeSpan, CancellationToken, Task> delay) {
    /// <summary>Whether a wait is left.</summary>
    public bool CanWait => Retries < delays.Count;

    /// <summary>How many waits were made, each before trying again.</summary>
    public int Retries { get; private set; }

    /// <summary>How long the waits made add up to.</summary>
    public TimeSpan Waited { get; private set; }

    /// <summary>Makes the next wait, never blocking the thread.</summary>
    /// <exception cref="InvalidOperationException">No wait is left.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task WaitAsync(CancellationToken cancellationToken) {
        if (!CanWait) {
            throw new InvalidOperationException("No wait is left.");
        }

        var next = delays[Retries];
        Retries++;
        Waited += next;
        await delay(next, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }
}
