using System.Text;
using NetSparkleUpdater;
using NetSparkleUpdater.Enums;
using NetSparkleUpdater.SignatureVerifiers;
using Oire.Stilion.Utils;
using Serilog;

namespace Oire.Stilion.Services;

/// <summary>
/// Checks for updates and downloads them, by NetSparkle's rules: an appcast signed with Ed25519, and installers
/// signed with the same key, whose public half is in Stilion (<see cref="UpdateSource.PublicKey"/>).
/// </summary>
/// <remarks>
/// <para>
/// Nothing the server sends is used before its signature was checked. Refused, whatever its signature: a version
/// that isn't newer, an address that isn't HTTPS, and a file of another size than the appcast says. The installer goes
/// into a folder of its own that no other user can write to, and is held open from its first check until it runs
/// (<see cref="DownloadedUpdate"/>).
/// </para>
/// <para>
/// NetSparkle's core gives the appcast's format and the signatures. Its <c>SparkleUpdater</c>, which would drive the
/// rest, isn't used: it downloads files of any size, and starts the installer from a script once the app has closed,
/// when a refusal of Windows' question would leave the user without Stilion.
/// </para>
/// <para>It shows nothing, and its members may be called on any thread.</para>
/// </remarks>
internal sealed class UpdateService: IUpdateService, IDisposable {
    /// <summary>The largest appcast read: it's read before anything says that it's Stilion's.</summary>
    internal const int MaximumAppcastSize = 4 * 1024 * 1024;

    /// <summary>What the appcast's signature adds to its address.</summary>
    internal const string SignatureSuffix = ".signature";

    /// <summary>
    /// The file with the version whose installer was started last, in <see cref="AppFolders.Updates"/>, until the
    /// next start has read it.
    /// </summary>
    internal const string AttemptFileName = "installing.txt";

    /// <summary>What the name of an installer's own log begins with, in <see cref="AppFolders.Logs"/>; its version follows.</summary>
    internal const string InstallerLogPrefix = "update-";

    /// <summary>
    /// How long a whole check may take, unless a test gives less: a server that sends a byte now and then is never
    /// silent. A download has no such limit, since a large installer over a slow line is no failure, and the user
    /// sees how far it is and can cancel it.
    /// </summary>
    internal static readonly TimeSpan DefaultCheckLimit = TimeSpan.FromMinutes(1);

    /// <summary>An Ed25519 signature is 88 characters; one more line break or two do no harm.</summary>
    private const int MaximumSignatureSize = 256;

    private const int PublicKeySize = 32;

    private readonly AppFolders folders;
    private readonly UpdateSource source;
    private readonly IInstallerStarter starter;
    private readonly LocalizedAppCastGenerator generator;
    private readonly UpdateDownloader downloader;
    private readonly TimeSpan checkLimit;
    private readonly ILogger logger;

    /// <summary>The update whose installer runs, held open until Stilion's process ends.</summary>
    private DownloadedUpdate? installing;

    /// <param name="folders">Where installers are downloaded to (<see cref="AppFolders.Updates"/>).</param>
    /// <param name="source">Where updates come from.</param>
    /// <param name="starter">What starts the installer.</param>
    /// <param name="getLanguage">Gives the interface language, for the release notes.</param>
    /// <param name="logger">Where failures are logged; Serilog's shared logger when null.</param>
    /// <param name="silenceLimit">
    /// How long the server may stay silent; <see cref="UpdateDownloader.DefaultSilenceLimit"/> when null.
    /// </param>
    /// <param name="checkLimit">How long a whole check may take; <see cref="DefaultCheckLimit"/> when null.</param>
    public UpdateService(
        AppFolders folders,
        UpdateSource source,
        IInstallerStarter starter,
        Func<string> getLanguage,
        ILogger? logger = null,
        TimeSpan? silenceLimit = null,
        TimeSpan? checkLimit = null
    ) {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(starter);

        this.folders = folders;
        this.source = source;
        this.starter = starter;
        this.checkLimit = checkLimit ?? DefaultCheckLimit;
        this.logger = (logger ?? Log.Logger).ForContext<UpdateService>();
        generator = new LocalizedAppCastGenerator(getLanguage, logger);
        downloader = new UpdateDownloader(source.IsAllowed, silenceLimit);
        CanCheck = IsPublicKey(source.PublicKey);
    }

    /// <inheritdoc/>
    public bool CanCheck { get; }

    /// <inheritdoc/>
    public bool NeedsAdministrator => starter.NeedsAdministrator;

    /// <summary>
    /// Whether <paramref name="key"/> is an Ed25519 public key, base64 of 32 bytes. NetSparkle takes any text, and
    /// for an empty one looks for a key in the current folder.
    /// </summary>
    internal static bool IsPublicKey(string key) {
        ArgumentNullException.ThrowIfNull(key);

        Span<byte> bytes = stackalloc byte[PublicKeySize * 2];
        return Convert.TryFromBase64String(key, bytes, out var count) && count == PublicKeySize;
    }

    /// <inheritdoc/>
    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default) {
        if (!CanCheck) {
            logger.Warning("Not checking for updates: this build has no public key, so it would refuse every appcast");
            return UpdateCheckResult.Failed;
        }

        // Never "up to date": such a copy would stay as it is for ever, without a word.
        if (ReadVersion(source.InstalledVersion) is null) {
            logger.Error("Not checking for updates: this copy's version, {Version}, can't be compared", source.InstalledVersion);
            return UpdateCheckResult.Failed;
        }

        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(checkLimit);
        try {
            return await Task.Run(() => ReadUpdateAsync(limited.Token), limited.Token).ConfigureAwait(false);
        } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            logger.Information("The check for updates was canceled");
            throw;
        } catch (OperationCanceledException) {
            logger.Warning("Couldn't check for updates: it took longer than {Limit}", checkLimit);
            return UpdateCheckResult.Failed;
        } catch (Exception error) when (error is not OutOfMemoryException) {
            // Most often the network.
            logger.Warning(error, "Couldn't check for updates");
            return UpdateCheckResult.Failed;
        }
    }

    /// <inheritdoc/>
    public async Task<DownloadedUpdate?> DownloadAsync(
        UpdateInfo update,
        IProgress<int> progress,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(progress);

        try {
            return await Task.Run(() => DownloadCheckedAsync(update, progress, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            logger.Information("The download of the update {Version} was canceled", update.Version);
            throw;
        } catch (Exception error) when (error is not OutOfMemoryException) {
            logger.Warning(error, "Couldn't download the update {Version}", update.Version);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> InstallAsync(DownloadedUpdate downloaded) {
        ArgumentNullException.ThrowIfNull(downloaded);

        var isStarted = false;
        try {
            if (IsNewer(downloaded.Update.Version) && await Task.Run(() => IsIntact(downloaded)).ConfigureAwait(false)) {
                logger.Information("Starting the installer of the update {Version}", downloaded.Update.Version);
                // Before it starts: Stilion closes as soon as the installer is ready.
                WriteAttempt(downloaded.Update.Version);
                isStarted = await starter.StartAsync(downloaded.FilePath, PrepareInstallerLog(downloaded.Update.Version))
                    .ConfigureAwait(false);
            } else {
                logger.Error("Refused the installer of the update {Version} just before it started", downloaded.Update.Version);
            }
        } catch (Exception error) when (error is not OutOfMemoryException) {
            logger.Error(error, "Couldn't start the installer of the update {Version}", downloaded.Update.Version);
        }

        if (isStarted) {
            installing = downloaded;
        } else {
            DeleteAttempt();
            downloaded.Dispose();
        }

        return isStarted;
    }

    /// <inheritdoc/>
    public UpdateAttempt? TakeLastAttempt() {
        string text;
        try {
            text = File.ReadAllText(Path.Combine(folders.Updates, AttemptFileName));
        } catch (FileNotFoundException) {
            return null;
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't read which update was installed last");
            return null;
        }

        // Told once, even when it can't be read as a version.
        DeleteAttempt();
        if (ReadVersion(text.Trim()) is not { } version) {
            logger.Warning("The update installed last has no version: {Text}", text);
            return null;
        }

        var isInstalled = ReadVersion(source.InstalledVersion) is { } installed && installed >= version;
        if (isInstalled) {
            logger.Information("The update {Version} is installed", version);
        } else {
            logger.Error(
                "The update {Version} wasn't installed: this is still {Installed}. The installer's log is in the logs folder",
                version,
                source.InstalledVersion
            );
        }

        return new UpdateAttempt(version, isInstalled);
    }

    /// <inheritdoc/>
    public void DeleteOldDownloads() {
        try {
            foreach (var folder in Directory.EnumerateDirectories(folders.Updates)) {
                DownloadedUpdate.DeleteFolder(folder);
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't list the installers of earlier updates");
        }
    }

    /// <summary>Drops the connections. An installer that runs stays held open until the process ends.</summary>
    public void Dispose() {
        downloader.Dispose();
        GC.KeepAlive(installing);
    }

    /// <summary>Keeps which version is being installed for the next start; without it, that start says nothing.</summary>
    private void WriteAttempt(Version version) {
        try {
            File.WriteAllText(Path.Combine(folders.Updates, AttemptFileName), version.ToString());
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't keep which update is being installed");
        }
    }

    private void DeleteAttempt() {
        try {
            File.Delete(Path.Combine(folders.Updates, AttemptFileName));
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't forget which update was being installed");
        }
    }

    /// <summary>
    /// Where the installer of <paramref name="version"/> writes its log, those of earlier updates deleted; null when
    /// there is no folder for it, since the installer stops when it can't write its log.
    /// </summary>
    private string? PrepareInstallerLog(Version version) {
        try {
            foreach (var old in Directory.EnumerateFiles(folders.Logs, InstallerLogPrefix + "*.log")) {
                File.Delete(old);
            }

            return Path.Combine(folders.Logs, $"{InstallerLogPrefix}{version}.log");
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "The installer keeps no log");
            return null;
        }
    }

    /// <summary>Reads the appcast, checks its signature, and only then looks at what it offers.</summary>
    private async Task<UpdateCheckResult> ReadUpdateAsync(CancellationToken cancellationToken) {
        logger.Information("Checking for updates at {Address}; this is {Version}", source.AppcastAddress, source.InstalledVersion);
        var bytes = await downloader.ReadAsync(source.AppcastAddress, MaximumAppcastSize, cancellationToken).ConfigureAwait(false);
        var signature = await downloader.ReadAsync(
            new Uri(source.AppcastAddress.AbsoluteUri + SignatureSuffix),
            MaximumSignatureSize,
            cancellationToken
        ).ConfigureAwait(false);
        if (!IsSigned(bytes, Encoding.ASCII.GetString(signature), source.PublicKey)) {
            logger.Error("Refused the appcast: it isn't signed with Stilion's key");
            return UpdateCheckResult.Failed;
        }

        // A byte order mark isn't XML once it's text.
        var appcast = generator.DeserializeAppCast(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
        var newest = appcast.Items
            .Where(static item => item.IsWindowsUpdate)
            .Select(static item => (Item: item, Version: ReadVersion(item.Version)))
            .Where(static offer => offer.Version is not null)
            .MaxBy(static offer => offer.Version);
        if (newest.Version is not { } version) {
            logger.Error("Refused the appcast: it offers no version for Windows");
            return UpdateCheckResult.Failed;
        }

        if (!IsNewer(version)) {
            logger.Information("Stilion is up to date: the newest version is {Version}", version);
            return UpdateCheckResult.UpToDate;
        }

        return ReadOffer(newest.Item, version) is { } update
            ? UpdateCheckResult.Available(update)
            : UpdateCheckResult.Failed;
    }

    /// <summary>The update <paramref name="item"/> offers; null when it lacks something, which is logged.</summary>
    private UpdateInfo? ReadOffer(AppCastItem item, Version version) {
        if (!Uri.TryCreate(item.DownloadLink, UriKind.Absolute, out var address) || !source.IsAllowed(address)) {
            logger.Error("Refused the update {Version}: its address isn't HTTPS: {Address}", version, item.DownloadLink);
            return null;
        }

        if (item.UpdateSize <= 0 || String.IsNullOrWhiteSpace(item.DownloadSignature)) {
            logger.Error("Refused the update {Version}: the appcast gives no size or no signature for it", version);
            return null;
        }

        logger.Information("The update {Version} is available, {Size} bytes", version, item.UpdateSize);
        return new UpdateInfo {
            Version = version,
            ReleaseNotes = ReadNotes(item.Description),
            Address = address,
            Size = item.UpdateSize,
            Signature = item.DownloadSignature,
        };
    }

    /// <summary>The notes as plain text; none when they can't be read, which stops nothing.</summary>
    private string ReadNotes(string? notes) {
        try {
            return ReleaseNotes.ToPlainText(notes ?? String.Empty);
        } catch (Exception error) when (error is not OutOfMemoryException) {
            logger.Warning(error, "Couldn't read the release notes");
            return String.Empty;
        }
    }

    /// <summary>Downloads the installer into a folder of its own and checks it; the folder goes when either fails.</summary>
    private async Task<DownloadedUpdate?> DownloadCheckedAsync(
        UpdateInfo update,
        IProgress<int> progress,
        CancellationToken cancellationToken
    ) {
        if (!IsNewer(update.Version)) {
            logger.Error("Refused the update {Version}: it isn't newer than {Installed}", update.Version, source.InstalledVersion);
            return null;
        }

        DeleteOldDownloads();
        var folder = Path.Combine(folders.Updates, Guid.NewGuid().ToString("N"));
        PrivateFolder.Create(folder);
        DownloadedUpdate? downloaded = null;
        var isAccepted = false;
        try {
            // Never a name from the server.
            var path = Path.Combine(folder, $"{Utils.Constants.App.CommandName}-v{update.Version}-setup.exe");
            logger.Information("Downloading the update {Version} from {Address}", update.Version, update.Address);
            await using (FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                await downloader.DownloadAsync(update.Address, file, update.Size, progress, cancellationToken).ConfigureAwait(false);
                file.Flush(flushToDisk: true);
            }

            // Held open from before the check, so what was checked is what stays there.
            downloaded = new DownloadedUpdate(update, path);
            if (!IsIntact(downloaded)) {
                logger.Error("Refused the installer of the update {Version}: it isn't signed with Stilion's key", update.Version);
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            isAccepted = true;
            logger.Information("The update {Version} is downloaded, and its signature is right", update.Version);
            return downloaded;
        } finally {
            if (!isAccepted) {
                downloaded?.Dispose();
                DownloadedUpdate.DeleteFolder(folder);
            }
        }
    }

    /// <summary>Whether the installer, read through the handle that holds it, has the size and the signature the appcast gives.</summary>
    private bool IsIntact(DownloadedUpdate downloaded) {
        var content = downloaded.Content;
        if (content.Length != downloaded.Update.Size) {
            return false;
        }

        var bytes = new byte[content.Length];
        content.Position = 0;
        content.ReadExactly(bytes);
        return IsSigned(bytes, downloaded.Update.Signature, source.PublicKey);
    }

    /// <summary>
    /// Whether <paramref name="signature"/> is that of <paramref name="data"/>, made with the private half of
    /// <paramref name="publicKey"/>; never when that isn't a key.
    /// </summary>
    internal static bool IsSigned(byte[] data, string signature, string publicKey) {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(signature);
        if (!IsPublicKey(publicKey)) {
            return false;
        }

        try {
            // A new one each time: it keeps what it was given until it has checked it. No key file, ever.
            Ed25519Checker checker = new(SecurityMode.Strict, publicKey, publicKeyFile: null);
            return checker.VerifySignature(signature.Trim(), data) == ValidationResult.Valid;
        } catch (Exception error) when (error is not OutOfMemoryException) {
            // A signature that isn't base64, or has another length.
            Log.ForContext<UpdateService>().Warning(error, "Couldn't read a signature");
            return false;
        }
    }

    /// <summary>Whether <paramref name="version"/> is newer than this copy; never when this copy's version can't be read.</summary>
    private bool IsNewer(Version version) => ReadVersion(source.InstalledVersion) is { } installed && version > installed;

    /// <summary>
    /// The version <paramref name="text"/> writes, such as 1.0.0.250, always with four numbers, so 1.1.0 and 1.1.0.0
    /// are equal; null when it isn't one.
    /// </summary>
    private static Version? ReadVersion(string? text) => Version.TryParse(text, out var version)
        ? new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision))
        : null;
}
