using Oire.Stilion.Utils.Constants;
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
    /// How long <see cref="Replace"/> waits between its tries, in order: 150 ms in all, as it may run on the GUI thread.
    /// </summary>
    private static readonly IReadOnlyList<TimeSpan> Waits = [
        TimeSpan.FromMilliseconds(10),
        TimeSpan.FromMilliseconds(20),
        TimeSpan.FromMilliseconds(40),
        TimeSpan.FromMilliseconds(80),
    ];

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

            Replace(temporaryPath, path);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            try {
                File.Delete(temporaryPath);
            } catch (Exception deleteError) when (deleteError is IOException or UnauthorizedAccessException) {
                (logger ?? Log.Logger).Warning(deleteError, "Couldn't delete the temporary file {Path}", temporaryPath);
            }

            throw;
        }
    }

    /// <summary>
    /// Renames <paramref name="source"/> to <paramref name="target"/>, over the file that may be there. While another
    /// program has one of the two open, as an antivirus scanner or a backup does for a moment, it's tried again.
    /// </summary>
    /// <exception cref="IOException">It couldn't be renamed.</exception>
    /// <exception cref="UnauthorizedAccessException">It may not be renamed, or the target is held still.</exception>
    public static void Replace(string source, string target) {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(target);

        for (var tries = 0; ; tries++) {
            try {
                File.Move(source, target, overwrite: true);
                return;
            } catch (Exception error) when (tries < Waits.Count && MayBeHeld(error)) {
                Thread.Sleep(Waits[tries]);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="error"/> may say that another program has the file open: a sharing or lock violation for the
    /// one renamed, and access denied for the one it replaces.
    /// </summary>
    private static bool MayBeHeld(Exception error) =>
        error is UnauthorizedAccessException or IOException { HResult: HResult.SharingViolation or HResult.LockViolation };
}
