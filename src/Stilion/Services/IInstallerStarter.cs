namespace Oire.Stilion.Services;

/// <summary>Starts an update's installer; tests have one of their own, which starts nothing.</summary>
internal interface IInstallerStarter {
    /// <summary>Whether Windows asks for administrator rights before the installer runs.</summary>
    bool NeedsAdministrator { get; }

    /// <summary>
    /// Starts the installer at <paramref name="path"/> and waits until it's ready to install, once the user has
    /// given Windows permission. It then waits for Stilion to close.
    /// </summary>
    /// <param name="path">The installer.</param>
    /// <param name="logPath">The file the installer writes what it does to; null for none.</param>
    /// <returns>Whether it's ready: false when it couldn't start, or the user refused.</returns>
    Task<bool> StartAsync(string path, string? logPath);
}
