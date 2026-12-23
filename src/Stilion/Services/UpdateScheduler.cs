using System.Globalization;
using Oire.Stilion.Documents;
using Oire.Stilion.Utils;
using Serilog;

namespace Oire.Stilion.Services;

/// <summary>
/// Looks for a new version in the background once a day, while the settings say so
/// (<see cref="Configuration.UpdateSettings.CheckAutomatically"/>): the first time a while after startup, so it
/// slows nothing. When it last worked is kept in a file, so starting Stilion again asks nothing more that day.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class UpdateScheduler: IDisposable {
    /// <summary>The file with the time of the last check that worked, in <see cref="AppFolders.Updates"/>.</summary>
    internal const string LastCheckFileName = "last-check.txt";

    /// <summary>How long after the windows are back the first check may come.</summary>
    internal static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);

    /// <summary>How often it looks whether a check is due: a computer that slept a day is late by this at most.</summary>
    internal static readonly TimeSpan Tick = TimeSpan.FromHours(1);

    /// <summary>The time between two checks.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>The time after a check that failed, as with no network yet.</summary>
    internal static readonly TimeSpan RetryInterval = TimeSpan.FromHours(4);

    private readonly IUpdateService updates;
    private readonly Func<Task<bool>> check;
    private readonly Func<bool> isWanted;
    private readonly AppFolders folders;
    private readonly IDelayTimer timer;
    private readonly TimeProvider clock;
    private readonly ILogger logger = Log.ForContext<UpdateScheduler>();
    private DateTimeOffset due;
    private bool hasCleaned;
    private bool isDisposed;

    /// <param name="updates">The app's updates.</param>
    /// <param name="check">Checks, tells the user of a new version, and says whether the check worked.</param>
    /// <param name="isWanted">Whether the user wants these checks, as the settings say now.</param>
    /// <param name="folders">Where the time of the last check is kept.</param>
    /// <param name="timer">What waits; WxKit's timer when null. Disposed with this.</param>
    /// <param name="clock">What time it is; the computer's when null.</param>
    public UpdateScheduler(
        IUpdateService updates,
        Func<Task<bool>> check,
        Func<bool> isWanted,
        AppFolders folders,
        IDelayTimer? timer = null,
        TimeProvider? clock = null
    ) {
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(isWanted);
        ArgumentNullException.ThrowIfNull(folders);

        this.updates = updates;
        this.check = check;
        this.isWanted = isWanted;
        this.folders = folders;
        this.timer = timer ?? new DelayTimer();
        this.clock = clock ?? TimeProvider.System;
        this.timer.Elapsed += OnElapsed;
    }

    /// <summary>
    /// Starts waiting for the first check, once the windows are there. Without a key to check updates with, there
    /// is nothing to wait for.
    /// </summary>
    public void Start() {
        if (isDisposed) {
            return;
        }

        if (!updates.CanCheck) {
            logger.Information("Not looking for updates in the background: this build has no public key");
            return;
        }

        timer.Start(FirstDelay);
    }

    /// <inheritdoc/>
    public void Dispose() {
        isDisposed = true;
        timer.Elapsed -= OnElapsed;
        timer.Dispose();
    }

    private async void OnElapsed(object? sender, EventArgs e) {
        try {
            if (!hasCleaned) {
                hasCleaned = true;
                due = ReadLastCheck() + Interval;
                await Task.Run(updates.DeleteOldDownloads);
            }

            // A last check in the future is a clock that was set back.
            var now = clock.GetUtcNow();
            if (!isDisposed && isWanted() && (now >= due || due > now + Interval)) {
                var hasWorked = await check();
                now = clock.GetUtcNow();
                due = now + (hasWorked ? Interval : RetryInterval);
                if (hasWorked) {
                    WriteLastCheck(now);
                }
            }
        } catch (Exception error) when (error is not OutOfMemoryException) {
            logger.Error(error, "Looking for updates in the background failed");
        }

        if (!isDisposed) {
            timer.Start(Tick);
        }
    }

    /// <summary>When the last check worked; long ago when that isn't known.</summary>
    private DateTimeOffset ReadLastCheck() {
        try {
            var text = File.ReadAllText(Path.Combine(folders.Updates, LastCheckFileName));
            if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)) {
                return time;
            }
        } catch (FileNotFoundException) {
            // The first time.
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't read when updates were last looked for");
        }

        return DateTimeOffset.UnixEpoch;
    }

    private void WriteLastCheck(DateTimeOffset time) {
        try {
            File.WriteAllText(
                Path.Combine(folders.Updates, LastCheckFileName),
                time.ToString("O", CultureInfo.InvariantCulture)
            );
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't write when updates were last looked for");
        }
    }
}
