using System.Text;

namespace Oire.Stilion.Utils;

/// <summary>
/// Keeps a name, a path or a line of code in one piece inside the text of a right-to-left interface, as in
/// Hebrew. There, punctuation at either end of it takes the direction of the sentence and goes to the wrong side:
/// <c>.gitignore</c> shows as "gitignore." and <c>C#</c> as "#C". A LEFT-TO-RIGHT MARK (U+200E), which shows
/// nothing, holds it in place.
/// </summary>
/// <remarks>
/// Everything put into a translated sentence goes through here already (<see cref="Translation"/>); a name shown
/// alone goes through <see cref="Show"/>, unless its control reads left to right
/// (<see cref="Ui.TextDirection"/>), which needs no mark. A mark is for text that is shown and nothing else: it
/// never goes into a file's name, a path, the clipboard, the editor, or a list the user types a name's first
/// letters in, and announcements and accessible names have it taken out (<see cref="Remove"/>). In a
/// left-to-right interface every member gives its text back as it is.
/// </remarks>
internal static class RightToLeftText {
    /// <summary>LEFT-TO-RIGHT MARK: invisible, of no width, and as strong as a Latin letter.</summary>
    public const char Mark = '\u200E';

    private const char RightToLeftMark = '\u200F';

    private static volatile bool isOn;

    /// <summary>Whether the interface is right to left (<see cref="InterfaceLanguages.Apply(String)"/>).</summary>
    public static bool IsOn {
        get => isOn;
        set => isOn = value;
    }

    /// <summary>
    /// <paramref name="text"/>, with a mark at each end that needs one. Text with a right-to-left letter stays
    /// as it is: it's a sentence, or a name that reads right to left. So does a number.
    /// </summary>
    public static string Show(string text) {
        ArgumentNullException.ThrowIfNull(text);

        if (!isOn || text.Length == 0) {
            return text;
        }

        var hasLetter = false;
        foreach (var rune in text.EnumerateRunes()) {
            if (IsRightToLeft(rune)) {
                return text;
            }

            hasLetter |= Rune.IsLetter(rune);
        }

        Rune.DecodeFromUtf16(text, out var first, out _);
        Rune.DecodeLastFromUtf16(text, out var last, out _);
        // A digit before a letter would go to the other side of it; after one, it stays.
        var start = HoldsItsPlace(first) || (!hasLetter && Rune.IsDigit(first)) ? String.Empty : Mark.ToString();
        var end = HoldsItsPlace(last) || Rune.IsDigit(last) ? String.Empty : Mark.ToString();
        return start.Length + end.Length == 0 ? text : start + text + end;
    }

    /// <summary>The names in <paramref name="names"/>, each as <see cref="Show"/> gives it, with commas between them.</summary>
    public static string Join(IEnumerable<string> names) {
        ArgumentNullException.ThrowIfNull(names);

        return String.Join(", ", names.Select(Show));
    }

    /// <summary><paramref name="text"/> without its marks, for what is said rather than shown.</summary>
    public static string Remove(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return isOn ? text.Replace(Mark.ToString(), String.Empty, StringComparison.Ordinal) : text;
    }

    private static bool HoldsItsPlace(Rune rune) => rune.Value == Mark || Rune.IsLetter(rune);

    /// <summary>Whether <paramref name="rune"/> is in a block of right-to-left scripts, Hebrew and Arabic among them.</summary>
    private static bool IsRightToLeft(Rune rune) => rune.Value is
        RightToLeftMark
        or (>= 0x0590 and <= 0x08FF)
        or (>= 0xFB1D and <= 0xFDFF)
        or (>= 0xFE70 and <= 0xFEFE)
        or (>= 0x10800 and <= 0x10FFF)
        or (>= 0x1E800 and <= 0x1EFFF);
}
