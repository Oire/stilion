using Serilog;

namespace Oire.Stilion.Services;

/// <summary>
/// An installer downloaded and checked, held open so that nothing can change, replace or move it until it has
/// started. Disposing it deletes it, with the folder it's alone in.
/// </summary>
internal sealed class DownloadedUpdate: IDisposable {
    /// <summary>Opens the installer at <paramref name="path"/>, which others can only read from now on.</summary>
    /// <exception cref="IOException">The file couldn't be opened, or another program is writing to it.</exception>
    public DownloadedUpdate(UpdateInfo update, string path) {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentException.ThrowIfNullOrEmpty(path);

        Update = update;
        FilePath = path;
        Content = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    /// <summary>The update it installs.</summary>
    public UpdateInfo Update { get; }

    /// <summary>The installer.</summary>
    public string FilePath { get; }

    /// <summary>The installer's bytes, read through the handle that keeps them from changing.</summary>
    public FileStream Content { get; }

    /// <inheritdoc/>
    public void Dispose() {
        Content.Dispose();
        DeleteFolder(Path.GetDirectoryName(FilePath)!);
    }

    /// <summary>Deletes a download's folder; one still in use stays for the next time.</summary>
    internal static void DeleteFolder(string folder) {
        try {
            Directory.Delete(folder, recursive: true);
        } catch (DirectoryNotFoundException) {
            // Gone already.
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            Log.ForContext<DownloadedUpdate>().Debug(error, "Couldn't delete the update's folder {Folder}", folder);
        }
    }
}
