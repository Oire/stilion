using System.Collections.Concurrent;

namespace Oire.Stilion.Tests.Services;

/// <summary>Keeps what is posted to it until the test runs it, as a busy GUI thread does.</summary>
internal sealed class HeldContext: SynchronizationContext {
    /// <summary>What was posted and not run yet, oldest first.</summary>
    public ConcurrentQueue<(SendOrPostCallback Callback, object? State)> Posted { get; } = [];

    /// <inheritdoc/>
    public override void Post(SendOrPostCallback d, object? state) => Posted.Enqueue((d, state));
}
