namespace Oire.Stilion.Services;

/// <summary>Who the running copy of Stilion is installed for (<see cref="InstalledCopy"/>).</summary>
internal enum InstallationScope {
    /// <summary>It isn't the installed copy, such as a build.</summary>
    None,

    /// <summary>This user alone.</summary>
    User,

    /// <summary>Every user of the computer.</summary>
    Everyone,
}
