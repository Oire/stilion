using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using Oire.Stilion.Services;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using Serilog;

namespace Oire.Stilion.Tools;

/// <summary>
/// Downloads a tool of the <see cref="ToolManifest"/> into a folder named after its version
/// (<see cref="AppFolders.GetToolFolder"/>), only ever because the user asked for it.
/// </summary>
/// <remarks>
/// <para>
/// Nothing of an archive is extracted before its size and SHA-256 were checked, through the same handle it's then read
/// with. Everything happens in a temporary folder beside the tool's own, which takes its name only once it's whole: a
/// half-written tool is never found, and two copies of Stilion that download the same tool don't meet.
/// </para>
/// <para>It shows nothing, and its members may be called on any thread.</para>
/// </remarks>
internal sealed class ToolDownloader: IDisposable {
    /// <summary>What the name of a temporary folder begins with, which no version's does.</summary>
    internal const string TemporaryPrefix = ".downloading-";

    /// <summary>
    /// How old a temporary folder must be to be deleted as one that a Stilion cut short left behind: a newer one may be
    /// another copy's, downloading now.
    /// </summary>
    internal static readonly TimeSpan AbandonedAfter = TimeSpan.FromDays(1);

    /// <summary>Windows x64 is the only platform the app runs on.</summary>
    private const string Platform = "win-x64";

    /// <summary>How many times the finished folder is tried to be given its name.</summary>
    private const int MaximumMoves = 10;

    private static readonly TimeSpan PauseBetweenMoves = TimeSpan.FromMilliseconds(200);

    private readonly AppFolders folders;
    private readonly ToolManifest manifest;
    private readonly UpdateDownloader downloader;
    private readonly ILogger logger;

    /// <param name="folders">Where the tools go.</param>
    /// <param name="manifest">The tools; the list Stilion was built with when null.</param>
    /// <param name="isAllowed">Whether an address may be read, redirections included; HTTPS alone when null.</param>
    /// <param name="logger">Where it writes what it did; Serilog's shared logger when null.</param>
    /// <param name="silenceLimit">
    /// How long the server may stay silent; <see cref="UpdateDownloader.DefaultSilenceLimit"/> when null.
    /// </param>
    public ToolDownloader(
        AppFolders folders,
        ToolManifest? manifest = null,
        Func<Uri, bool>? isAllowed = null,
        ILogger? logger = null,
        TimeSpan? silenceLimit = null
    ) {
        ArgumentNullException.ThrowIfNull(folders);

        this.folders = folders;
        this.manifest = manifest ?? ToolManifest.Embedded;
        this.logger = (logger ?? Log.Logger).ForContext<ToolDownloader>();
        downloader = new UpdateDownloader(isAllowed ?? UpdateSource.IsHttps, silenceLimit);
    }

    /// <summary>The folder the tool <paramref name="id"/> goes to, whether it's there or not.</summary>
    public string GetFolder(string id) => folders.GetToolFolder(id, manifest.GetTool(id).Version);

    /// <summary>
    /// Downloads the tool <paramref name="id"/>, checks it, puts it into its folder, and deletes its other versions;
    /// one in use stays. Whatever goes wrong before the tool is in place leaves nothing behind.
    /// </summary>
    /// <param name="id">The tool's <see cref="Tool.Id"/>.</param>
    /// <param name="progress">Told each percent that has arrived.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <exception cref="ToolDownloadException">It couldn't be downloaded; the log has why.</exception>
    /// <exception cref="OperationCanceledException">It was stopped.</exception>
    public async Task DownloadAsync(string id, IProgress<int> progress, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(progress);
        var tool = manifest.GetTool(id);

        try {
            await Task.Run(() => InstallAsync(tool, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
        } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            logger.Information("The download of {Tool} {Version} was canceled", tool.Id, tool.Version);
            throw;
        } catch (Exception error) when (error is not OutOfMemoryException) {
            logger.Error(error, "Couldn't download {Tool} {Version}", tool.Id, tool.Version);
            throw error as ToolDownloadException
                ?? new ToolDownloadException(ReasonOf(error), $"{tool.Id} couldn't be downloaded.", error);
        }
    }

    /// <summary>Drops the connections.</summary>
    public void Dispose() => downloader.Dispose();

    private static ToolDownloadError ReasonOf(Exception error) => error switch {
        // With a status, the server was reached, and refused.
        HttpRequestException { StatusCode: null } or TimeoutException => ToolDownloadError.Connection,
        InvalidDataException => ToolDownloadError.WrongFile,
        IOException { HResult: HResult.DiskFull } or UnauthorizedAccessException => ToolDownloadError.Disk,
        _ => ToolDownloadError.Other,
    };

    private async Task InstallAsync(Tool tool, IProgress<int> progress, CancellationToken cancellationToken) {
        var archive = tool.Archives.FirstOrDefault(static archive => archive.Platform == Platform)
            ?? throw new InvalidOperationException($"tools.json has no archive of {tool.Id} for {Platform}.");
        var target = folders.GetToolFolder(tool.Id, tool.Version);
        // On the same disk as the target, or it couldn't be renamed.
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, TemporaryPrefix + Guid.NewGuid().ToString("N"));
        try {
            var extracted = Path.Combine(temporary, "extracted");
            Directory.CreateDirectory(extracted);
            await using (FileStream file = new(
                Path.Combine(temporary, "archive"),
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None
            )) {
                logger.Information("Downloading {Tool} {Version} from {Address}", tool.Id, tool.Version, archive.Url);
                await FetchAsync(archive, file, progress, cancellationToken).ConfigureAwait(false);
                await ExtractAsync(archive, file, extracted, cancellationToken).ConfigureAwait(false);
            }

            await PutInPlaceAsync(FindRoot(extracted), target, temporary, cancellationToken).ConfigureAwait(false);
            logger.Information("{Tool} {Version} is in {Folder}", tool.Id, tool.Version, target);
            MoveOthersAway(target, temporary);
        } finally {
            Delete(temporary);
        }
    }

    /// <summary>Downloads the archive into <paramref name="file"/>, and refuses it unless it's the one expected.</summary>
    private async Task FetchAsync(ToolArchive archive, FileStream file, IProgress<int> progress, CancellationToken cancellationToken) {
        try {
            await downloader.DownloadAsync(archive.Url, file, archive.Size, progress, cancellationToken).ConfigureAwait(false);
        } catch (IOException error) when (error.HResult != HResult.DiskFull) {
            // The file is open already, so only the connection can have broken off.
            throw new ToolDownloadException(ToolDownloadError.Connection, $"The download from {archive.Url} broke off.", error);
        }

        file.Position = 0;
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false));
        if (!String.Equals(hash, archive.Sha256, StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidDataException($"The file at {archive.Url} has the SHA-256 {hash}, not the {archive.Sha256} expected.");
        }

        file.Position = 0;
    }

    /// <summary>
    /// Extracts the archive into <paramref name="folder"/>. .NET's own extraction refuses an entry that climbs out of it
    /// with <c>..</c> and a link that leads out of it, and writes one with an absolute name inside.
    /// </summary>
    private static async Task ExtractAsync(ToolArchive archive, FileStream file, string folder, CancellationToken cancellationToken) {
        var name = archive.Url.AbsolutePath;
        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) {
            await ZipFile.ExtractToDirectoryAsync(file, folder, cancellationToken).ConfigureAwait(false);
        } else if (name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)) {
            await using GZipStream content = new(file, CompressionMode.Decompress);
            await TarFile.ExtractToDirectoryAsync(content, folder, overwriteFiles: false, cancellationToken).ConfigureAwait(false);
        } else {
            throw new InvalidDataException($"{archive.Url} is neither a .zip nor a .tar.gz file.");
        }
    }

    /// <summary>The one folder that most archives hold everything in, named after the version, or else <paramref name="folder"/>.</summary>
    private static string FindRoot(string folder) =>
        Directory.GetFileSystemEntries(folder) is [var single] && Directory.Exists(single) ? single : folder;

    /// <summary>Gives <paramref name="source"/> the name <paramref name="target"/>, in place of a damaged tool there.</summary>
    private async Task PutInPlaceAsync(string source, string target, string temporary, CancellationToken cancellationToken) {
        for (var move = 1; ; move++) {
            try {
                if (Directory.Exists(target)) {
                    if (IsWhole(source, target)) {
                        logger.Information("Another copy of Stilion has put the same tool in {Folder} already", target);
                        return;
                    }

                    // Such as one whose program an antivirus took away.
                    logger.Warning("Replacing the damaged tool in {Folder}", target);
                    Directory.Move(target, Path.Combine(temporary, $"damaged-{move}"));
                }

                Directory.Move(source, target);
                return;
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException && move < MaximumMoves) {
                // An antivirus still reads the new files, or another copy of Stilion was faster by a moment.
                logger.Debug(error, "Couldn't move the tool to {Folder} yet", target);
                await Task.Delay(PauseBetweenMoves, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Whether every file of <paramref name="source"/> is in <paramref name="target"/> too, of the same size.</summary>
    private static bool IsWhole(string source, string target) =>
        new DirectoryInfo(source).EnumerateFiles("*", SearchOption.AllDirectories).All(file => {
            FileInfo there = new(Path.Combine(target, Path.GetRelativePath(source, file.FullName)));
            return there.Exists && there.Length == file.Length;
        });

    /// <summary>
    /// Moves the tool's other versions, and what downloads cut short left, into <paramref name="temporary"/>, which is
    /// about to be deleted. Windows moves a folder whole or, while a file in it is open, not at all, so no other copy of
    /// Stilion ever finds half a tool. A program that runs is moved, but not deleted: it goes after a later download.
    /// </summary>
    private void MoveOthersAway(string target, string temporary) {
        List<DirectoryInfo> others;
        try {
            others = [
                .. new DirectoryInfo(Path.GetDirectoryName(target)!).EnumerateDirectories()
                    .Where(folder => !String.Equals(folder.Name, Path.GetFileName(target), StringComparison.OrdinalIgnoreCase))
                    .Where(static folder => !folder.Name.StartsWith(TemporaryPrefix, StringComparison.Ordinal)
                        || DateTime.UtcNow - folder.LastWriteTimeUtc > AbandonedAfter),
            ];
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't look for other versions beside {Folder}", target);
            return;
        }

        foreach (var folder in others) {
            var path = folder.FullName;
            try {
                Directory.Move(path, Path.Combine(temporary, $"old-{folder.Name}"));
                logger.Information("Removed {Folder}", path);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                logger.Information(error, "Couldn't remove {Folder}: it's in use", path);
            }
        }
    }

    /// <summary>Deletes a temporary folder; what is left of it is deleted after a later download.</summary>
    private void Delete(string folder) {
        try {
            Directory.Delete(folder, recursive: true);
        } catch (DirectoryNotFoundException) {
            // It couldn't even be made.
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't delete {Folder}", folder);
        }
    }
}
