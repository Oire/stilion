namespace Oire.Stilion.Engine.Utils;

/// <summary>
/// Tells a path where nothing is from one that can't be looked at. <see cref="File.Exists"/> and
/// <see cref="Directory.Exists"/> say false for both: for a folder that denies access, a share that doesn't answer or a
/// drive that isn't ready as much as for a file deleted.
/// </summary>
public static class PathPresence {
    /// <summary>Whether the system says that nothing is at <paramref name="path"/>: neither it nor its folder is there.</summary>
    /// <returns>True when nothing is there; false when something is, a link whose target is gone included.</returns>
    /// <exception cref="IOException">It can't be told.</exception>
    /// <exception cref="UnauthorizedAccessException">It can't be told: access is denied.</exception>
    public static bool IsMissing(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        try {
            _ = File.GetAttributes(path);
            return false;
        } catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) {
            return true;
        }
    }

    /// <summary>Whether something is, or may be, at <paramref name="path"/>: false only when the system says that nothing is.</summary>
    public static bool MayBeThere(string path) {
        try {
            return !IsMissing(path);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            return true;
        }
    }
}
