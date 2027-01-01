namespace Oire.Stilion.Engine.Utils.Constants;

/// <summary>How large a file may be for what the app and the Engine do with it.</summary>
public static class FileLimit {
    /// <summary>
    /// The largest file the editor opens, in megabytes of 1,024 × 1,024 bytes, and so the largest a search looks into:
    /// the largest that was opened, edited and saved in a measurement (plan 004, Task 12a). Files in parts
    /// (plan 009) take its place.
    /// </summary>
    public const int MaximumMegabytes = 120;

    /// <summary>
    /// The largest file the editor opens without asking first, in the same megabytes: past it, opening takes over ten
    /// seconds and most of a gigabyte of memory.
    /// </summary>
    public const int UnaskedMegabytes = 100;
}
