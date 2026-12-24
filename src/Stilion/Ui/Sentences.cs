using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>Sentences that more than one part of the window says or shows, so all of them say the same.</summary>
internal static class Sentences {
    /// <summary><paramref name="first"/> and <paramref name="second"/> with a space between.</summary>
    public static string Join(string first, string second) =>
        // TRANSLATORS: Two sentences said one after the other, such as "Replaced." and "Line 12: x = 1".
        _p("two sentences", "{0} {1}", first, second);

    /// <summary>Said once the full path of the file or folder <paramref name="name"/> is on the clipboard.</summary>
    public static string CopiedPath(string name) =>
        // TRANSLATORS: {0} is the name of a file or a folder.
        _("Copied the path of {0}.", name);

    /// <summary>
    /// "Line 12: " and the line a match is on, without its indentation; or that there's nothing on it.
    /// </summary>
    /// <param name="number">The line's number, counted from 1.</param>
    /// <param name="text">The line's text, without its line break.</param>
    /// <param name="maximumLength">The most characters of the text; the rest is left out.</param>
    public static string DescribeLine(int number, string text, int maximumLength = Int32.MaxValue) {
        ArgumentNullException.ThrowIfNull(text);

        var shown = text.Trim();
        if (shown.Length == 0) {
            // TRANSLATORS: {0} is the number of a line with nothing on it but spaces or tabs.
            return _("Line {0}, blank.", number);
        }

        if (shown.Length > maximumLength) {
            // Never half a surrogate pair.
            var cut = Char.IsHighSurrogate(shown[maximumLength - 1]) ? maximumLength - 1 : maximumLength;
            shown = shown[..cut].TrimEnd();
        }

        // TRANSLATORS: {0} is the number of the line a match was found on, {1} the line's text.
        return _("Line {0}: {1}", number, shown);
    }
}
