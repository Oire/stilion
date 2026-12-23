namespace Oire.Stilion.Services;

/// <summary>Finds, downloads and starts updates (<see cref="UpdateService"/>); tests of the interface have their own.</summary>
internal interface IUpdateService {
    /// <summary>
    /// Whether a check can find anything: false while <see cref="UpdateSource.PublicKey"/> is no key, since every
    /// appcast would be refused.
    /// </summary>
    bool CanCheck { get; }

    /// <summary>Whether Windows asks for administrator rights before it installs an update.</summary>
    bool NeedsAdministrator { get; }

    /// <summary>Asks the server once whether there is a newer version. A failure, or a server that takes too long, is logged, never thrown.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads the installer of <paramref name="update"/> and checks it. Null when it couldn't, or when the file
    /// was refused, which is logged; nothing is left on the disk then.
    /// </summary>
    /// <param name="update">What <see cref="CheckAsync"/> found.</param>
    /// <param name="progress">How much has arrived, in percent, told once for each.</param>
    /// <param name="cancellationToken">Stops the download, and deletes what has arrived.</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    Task<DownloadedUpdate?> DownloadAsync(UpdateInfo update, IProgress<int> progress, CancellationToken cancellationToken);

    /// <summary>
    /// Checks the installer once more and starts it. It waits until Stilion has closed, installs the update and
    /// starts Stilion again, so close Stilion at once when this says true.
    /// </summary>
    /// <returns>
    /// Whether it runs: false when the file was refused, or when the user didn't give Windows permission, which
    /// changes nothing; the installer is deleted then.
    /// </returns>
    Task<bool> InstallAsync(DownloadedUpdate downloaded);

    /// <summary>
    /// How the last update Stilion closed for ended, told once: the installer runs without its messages and opens
    /// Stilion again whether or not it could install, so only this copy's version says it. A failure is logged.
    /// </summary>
    /// <returns>Null when no installer was started since the last call.</returns>
    UpdateAttempt? TakeLastAttempt();

    /// <summary>Deletes the installers of earlier updates, which can't delete themselves; call it off the GUI thread.</summary>
    void DeleteOldDownloads();
}
