namespace Oire.Stilion.Services.Associations;

/// <summary>Reads the types of file the user typed in a field, such as <c>.foo, bar</c>.</summary>
internal static class FileTypeParser {
    /// <summary>More characters than any type has.</summary>
    private const int LongestType = 64;

    private static readonly char[] Separators = [' ', '\t', '\r', '\n', '\u00A0', ',', ';'];

    private static readonly char[] Forbidden = Path.GetInvalidFileNameChars();

    /// <summary>
    /// What Windows itself runs or opens: programs, what installs them, and shortcuts. Scripts, which a program such as
    /// Python or Windows Script Host runs, aren't among them.
    /// </summary>
    private static readonly HashSet<string> OfWindows = [
        ".exe", ".com", ".bat", ".cmd", ".pif", ".scr", ".cpl", ".msc",
        ".msi", ".msp", ".msu", ".msix", ".msixbundle", ".appx", ".appxbundle",
        ".lnk", ".url", ".appref-ms",
    ];

    /// <summary>Each type in <paramref name="text"/> as it was typed, between spaces, commas or semicolons.</summary>
    public static IReadOnlyList<string> Split(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return text.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// The extension <paramref name="typed"/> stands for, with its dot and in lower case; null when it can't be one. Windows
    /// goes by what comes after the last dot of a name alone, so one with a dot inside isn't any.
    /// </summary>
    public static string? Parse(string typed) {
        ArgumentNullException.ThrowIfNull(typed);

        var type = typed.StartsWith('.') ? typed[1..] : typed;
        return type.Length is 0 or > LongestType || type.Contains('.') || type.IndexOfAny(Forbidden) >= 0
            ? null
            : $".{type.ToLowerInvariant()}";
    }

    /// <summary>Whether <paramref name="extension"/>, as <see cref="Parse"/> gives it, is Windows' own, which no other program should open.</summary>
    public static bool IsOfWindows(string extension) => OfWindows.Contains(extension);
}
