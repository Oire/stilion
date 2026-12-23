using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// Says what's wrong with a name typed for a new or renamed file or folder, in a short sentence, or
/// nothing when the file system takes it: Windows' rules for a local workspace on Windows, and a
/// slash and the NUL character alone elsewhere (Phase 5's Linux workspaces).
/// </summary>
internal static class NameChecker {
    /// <summary>The characters no name may hold on Windows, as File Explorer lists them.</summary>
    private const string WindowsReservedCharacters = "\\/:*?\"<>|";

    /// <summary>The names Windows keeps for devices, with or without an extension.</summary>
    private static readonly HashSet<string> WindowsDeviceNames = new(
        [
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        ],
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>
    /// What's wrong with <paramref name="name"/> as a file's or folder's name, or null when nothing is.
    /// </summary>
    /// <param name="name">The name typed.</param>
    /// <param name="isWindows">Whether Windows' rules apply: a local workspace on Windows.</param>
    public static string? Check(string name, bool isWindows) {
        ArgumentNullException.ThrowIfNull(name);

        if (String.IsNullOrWhiteSpace(name)) {
            return _("Type a name.");
        }

        if (!isWindows) {
            return name.Contains('/', StringComparison.Ordinal) || name.Contains('\0', StringComparison.Ordinal)
                || name is "." or ".."
                ? _("A name can't contain a slash, or be a dot or two dots.")
                : null;
        }

        if (name.Any(character => character < ' ' || WindowsReservedCharacters.Contains(character))) {
            // TRANSLATORS: The characters are listed as File Explorer lists them.
            return _("A name can't contain any of these characters: \\ / : * ? \" < > |");
        }

        if (name.EndsWith('.') || name.EndsWith(' ')) {
            return _("A name can't end with a dot or a space.");
        }

        var stem = name.Split('.')[0].TrimEnd(' ');
        if (WindowsDeviceNames.Contains(stem)) {
            // TRANSLATORS: {0} is a name such as CON or NUL, which no file may have.
            return _("Windows reserves the name {0}. Choose another.", stem.ToUpperInvariant());
        }

        return null;
    }
}
