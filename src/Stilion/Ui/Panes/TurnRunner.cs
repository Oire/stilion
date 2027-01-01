using System.Diagnostics;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// Does long work on the GUI thread in short turns, a step after another until the time of a turn is over, and lets the
/// window take keys between them.
/// </summary>
/// <remarks>
/// The limit is time rather than a number of steps, since a step may take ten times as long with a screen reader
/// running, which hears of each item a tree makes or removes. Every member must be called on the GUI thread.
/// </remarks>
/// <param name="runTurn">Runs one turn, most often <see cref="RunFor"/> with the next step, and returns whether there's more to do.</param>
internal sealed class TurnRunner(Func<bool> runTurn) {
    /// <summary>How long a turn takes, less than a key held down repeats in.</summary>
    internal static readonly TimeSpan TurnLength = TimeSpan.FromMilliseconds(15);

    /// <summary>Whether turns are still to come.</summary>
    internal bool IsRunning { get; private set; }

    /// <summary>
    /// Runs <paramref name="step"/> again and again until <see cref="TurnLength"/> is over, once at least, or until it
    /// returns false, when there was nothing left to do.
    /// </summary>
    /// <returns>Whether there may be more to do.</returns>
    internal static bool RunFor(Func<bool> step) {
        ArgumentNullException.ThrowIfNull(step);

        var started = Stopwatch.GetTimestamp();
        do {
            if (!step()) {
                return false;
            }
        } while (Stopwatch.GetElapsedTime(started) < TurnLength);

        return true;
    }

    /// <summary>Has the work done until none is left. Turns already under way take what is new too.</summary>
    /// <param name="isNow">Whether the first turn comes at once, rather than after the keys waiting.</param>
    internal async void Start(bool isNow) {
        if (IsRunning) {
            return;
        }

        IsRunning = true;
        try {
            if (isNow && !runTurn()) {
                return;
            }

            do {
                // Not Task.Yield, whose turn could come again before the keys'.
                await Task.Delay(1);
            } while (runTurn());
        } finally {
            IsRunning = false;
        }
    }
}
