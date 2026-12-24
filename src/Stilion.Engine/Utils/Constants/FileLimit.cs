namespace Oire.Stilion.Engine.Utils.Constants;

/// <summary>How large a file may be for what the app and the Engine do with it.</summary>
public static class FileLimit {
    /// <summary>
    /// The largest file the editor opens, in megabytes of 1,024 × 1,024 bytes, and so the largest a search looks into.
    /// </summary>
    public const int MaximumMegabytes = 100;
}
