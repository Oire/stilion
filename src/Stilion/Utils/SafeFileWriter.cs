using Serilog;

namespace Oire.Stilion.Utils;

/// <summary>
/// Writes a file whole or not at all: the settings, the session, its backups and imported themes go
/// through a temporary file in the same folder, flushed to the disk, then renamed over the old file,
/// so a crash, or a write that fails, leaves the previous file whole.
/// </summary>
internal static class SafeFileWriter {
    /// <summary>
    /// What a temporary file's name ends with, after the file's own name and a unique part: what a
    /// write that never finished left can be found and deleted by it.
    /// </summary>
    public const string TemporarySuffix = ".tmp";

    /// <summary>What a file that doesn't parse is renamed with, such as <c>settings.json.bad</c>.</summary>
    public const string BrokenSuffix = ".bad";

    /// <summary>
    /// Writes <paramref name="bytes"/> to a temporary file beside <paramref name="path"/>, flushed to
    /// the disk, then renames it over <paramref name="path"/>. A failure leaves the file before whole,
    /// and no temporary file behind; a temporary file that can't be deleted is logged.
    /// </summary>
    /// <param name="path">The file to write.</param>
    /// <param name="bytes">What it is to hold.</param>
    /// <param name="logger">Where a temporary file that couldn't be deleted is logged; Serilog's shared logger when null.</param>
    /// <exception cref="IOException">The file couldn't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be written.</exception>
    public static void Write(string path, ReadOnlySpan<byte> bytes, ILogger? logger = null) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var temporaryPath = $"{path}.{Guid.NewGuid():N}{TemporarySuffix}";
        try {
            using (FileStream stream = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite: true);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            try {
                File.Delete(temporaryPath);
            } catch (Exception deleteError) when (deleteError is IOException or UnauthorizedAccessException) {
                (logger ?? Log.Logger).Warning(deleteError, "Couldn't delete the temporary file {Path}", temporaryPath);
            }

            throw;
        }
    }
}
