namespace Oire.Punctum.Utils;

/// <summary>
/// The names Windows keeps for devices (<c>CON</c>, <c>AUX</c>, <c>COM1</c> and the rest), which no
/// file or folder can take, with an extension or without.
/// </summary>
internal static class DeviceNames {
    private static readonly string[] Names = [
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>
    /// <paramref name="name"/>, a file's or a folder's name, as one Windows takes for a file: with
    /// <c>_</c> before it when what comes before its first dot is a device's name, such as
    /// <c>Con.json</c>.
    /// </summary>
    public static string Avoid(string name) {
        ArgumentNullException.ThrowIfNull(name);

        var dot = name.IndexOf('.', StringComparison.Ordinal);
        var stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ');
        return Names.Contains(stem, StringComparer.OrdinalIgnoreCase) ? "_" + name : name;
    }
}
