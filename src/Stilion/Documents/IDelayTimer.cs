namespace Oire.Stilion.Documents;

/// <summary>
/// A timer that raises <see cref="Elapsed"/> once, on the GUI thread, a while after it was last
/// started: started again before then, it waits the whole delay again. <see cref="DelayTimer"/> runs
/// on WxKit's <see cref="WxKit.Timer"/>; tests give one they fire themselves.
/// </summary>
internal interface IDelayTimer: IDisposable {
    /// <summary>Raised on the GUI thread once the delay passed since the last <see cref="Start"/>.</summary>
    event EventHandler? Elapsed;

    /// <summary>Whether <see cref="Elapsed"/> is still to come.</summary>
    bool IsRunning { get; }

    /// <summary>Starts waiting <paramref name="delay"/>, from now, whether it was waiting or not.</summary>
    /// <returns>Whether it started: false when the system couldn't start a timer.</returns>
    bool Start(TimeSpan delay);

    /// <summary>Stops waiting: <see cref="Elapsed"/> doesn't come until it's started again.</summary>
    void Stop();
}
