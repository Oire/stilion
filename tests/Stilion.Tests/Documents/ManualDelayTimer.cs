using Oire.Stilion.Documents;

namespace Oire.Stilion.Tests.Documents;

/// <summary>
/// An <see cref="IDelayTimer"/> that waits for nothing: the test fires it (<see cref="Fire"/>), so a
/// save after a delay comes exactly when the test says, with no clock and no sleep.
/// </summary>
internal sealed class ManualDelayTimer: IDelayTimer {
    public event EventHandler? Elapsed;

    public bool IsRunning { get; private set; }

    /// <summary>How many times it was started, each start waiting the whole delay again.</summary>
    public int Starts { get; private set; }

    /// <summary>The delay it was last started with.</summary>
    public TimeSpan? LastDelay { get; private set; }

    /// <summary>Whether it was disposed.</summary>
    public bool IsDisposed { get; private set; }

    public bool Start(TimeSpan delay) {
        IsRunning = true;
        Starts++;
        LastDelay = delay;
        return true;
    }

    public void Stop() => IsRunning = false;

    /// <summary>The delay passed: raises <see cref="Elapsed"/>, as the timer would, if it's running.</summary>
    /// <returns>Whether it was running.</returns>
    public bool Fire() {
        if (!IsRunning) {
            return false;
        }

        IsRunning = false;
        Elapsed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Dispose() {
        IsDisposed = true;
        IsRunning = false;
    }
}
