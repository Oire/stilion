namespace Oire.Stilion.Services;

/// <summary>How a check for updates ended.</summary>
internal enum UpdateCheckOutcome {
    /// <summary>There is a newer version.</summary>
    Available,

    /// <summary>The check worked, and there is nothing newer.</summary>
    UpToDate,

    /// <summary>
    /// The check didn't work, or what it read was refused, such as an appcast that isn't signed with Stilion's
    /// key. The log says why.
    /// </summary>
    Failed,
}
