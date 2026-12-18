using WxKit;

namespace Oire.Punctum.Documents;

/// <summary>An <see cref="IDelayTimer"/> on WxKit's <see cref="Timer"/>, once per start.</summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class DelayTimer: IDelayTimer {
    private readonly Timer timer = new();

    /// <summary>Creates the timer, which waits for nothing until it's started.</summary>
    public DelayTimer() => timer.Tick += (_, _) => Elapsed?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc/>
    public event EventHandler? Elapsed;

    /// <inheritdoc/>
    public bool IsRunning => timer.IsRunning;

    /// <inheritdoc/>
    public bool Start(TimeSpan delay) => timer.Start(delay, oneShot: true);

    /// <inheritdoc/>
    public void Stop() => timer.Stop();

    /// <inheritdoc/>
    public void Dispose() => timer.Dispose();
}
