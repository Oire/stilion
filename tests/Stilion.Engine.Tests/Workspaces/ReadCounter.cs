namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>
/// Keeps each number of bytes a read told of, on the thread that read them: <see cref="Progress{T}"/> would tell of them
/// later, and out of order.
/// </summary>
internal sealed class ReadCounter: IProgress<long> {
    /// <summary>What the read told of, in order.</summary>
    public List<long> Counts { get; } = [];

    /// <summary>Called with each number once it's kept; null for nothing.</summary>
    public Action<long>? Counted { get; init; }

    /// <inheritdoc/>
    public void Report(long value) {
        Counts.Add(value);
        Counted?.Invoke(value);
    }
}
