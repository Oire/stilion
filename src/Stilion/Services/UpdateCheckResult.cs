namespace Oire.Stilion.Services;

/// <summary>What a check for updates found.</summary>
/// <param name="Outcome">How the check ended.</param>
/// <param name="Update">The update, when <paramref name="Outcome"/> is <see cref="UpdateCheckOutcome.Available"/>.</param>
internal sealed record UpdateCheckResult(UpdateCheckOutcome Outcome, UpdateInfo? Update = null) {
    /// <summary>The check worked, and there is nothing newer.</summary>
    public static UpdateCheckResult UpToDate { get; } = new(UpdateCheckOutcome.UpToDate);

    /// <summary>The check didn't work, or what it read was refused.</summary>
    public static UpdateCheckResult Failed { get; } = new(UpdateCheckOutcome.Failed);

    /// <summary>The check found <paramref name="update"/>.</summary>
    public static UpdateCheckResult Available(UpdateInfo update) => new(UpdateCheckOutcome.Available, update);
}
