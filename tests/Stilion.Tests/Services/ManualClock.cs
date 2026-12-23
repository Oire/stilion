namespace Oire.Stilion.Tests.Services;

/// <summary>A clock the test sets.</summary>
internal sealed class ManualClock: TimeProvider {
    /// <summary>What time it is.</summary>
    public DateTimeOffset Now { get; set; } = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => Now;
}
