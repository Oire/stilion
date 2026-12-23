namespace Oire.Stilion.Tests.Services;

/// <summary>Keeps every percent it's told, at once and on the thread that tells it.</summary>
internal sealed class CollectingProgress: IProgress<int> {
    private readonly Lock gate = new();
    private readonly List<int> percents = [];

    /// <summary>The percents so far, in order.</summary>
    public IReadOnlyList<int> Percents {
        get {
            lock (gate) {
                return [.. percents];
            }
        }
    }

    /// <inheritdoc/>
    public void Report(int value) {
        lock (gate) {
            percents.Add(value);
        }
    }
}
