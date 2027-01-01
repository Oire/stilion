using System.Text;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// The text of a menu item made from a name the user gave, such as a file's or a theme's: its
/// ampersands standing for themselves, and in a numbered list, its number as its mnemonic; and back,
/// the name of a command from its item's text (<see cref="NameOf"/>).
/// </summary>
internal static class MenuText {
    /// <summary>How many items have a number as their mnemonic: 1 to 9, then 1&amp;0.</summary>
    public const int NumberedCount = 10;

    /// <summary><paramref name="text"/> with each ampersand standing for itself rather than marking a mnemonic.</summary>
    public static string Escape(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return text.Replace("&", "&&", StringComparison.Ordinal);
    }

    /// <summary>
    /// What <paramref name="label"/>, a menu's or an item's, such as "Save &amp;As...", calls it: "Save As", with no
    /// mnemonic, nor the three dots of one that asks for more.
    /// </summary>
    public static string NameOf(string label) {
        ArgumentNullException.ThrowIfNull(label);

        StringBuilder name = new(label.Length);
        for (var i = 0; i < label.Length; i++) {
            // "&&" is an ampersand shown as such.
            if (label[i] == '&' && ++i == label.Length) {
                break;
            }

            name.Append(label[i]);
        }

        const string Dots = "...";
        var text = name.ToString();
        return text.EndsWith(Dots, StringComparison.Ordinal) ? text[..^Dots.Length].TrimEnd() : text;
    }

    /// <summary>
    /// The text of an item called <paramref name="text"/> that has no mnemonic of its own, which Windows takes by
    /// its first letter.
    /// </summary>
    /// <remarks>
    /// In a right-to-left interface, a name that starts with a digit or punctuation starts with a mark instead
    /// (<see cref="RightToLeftText"/>), so what comes after the mark is made the mnemonic: the same key takes it.
    /// </remarks>
    public static string Named(string text) {
        var shown = Escape(RightToLeftText.Show(text));
        return shown.Length > 1 && shown[0] == RightToLeftText.Mark && shown[1] != '&' ? shown.Insert(1, "&") : shown;
    }

    /// <summary>
    /// The text of the item at <paramref name="index"/>, from 0, of a numbered list, showing
    /// <paramref name="text"/> (<see cref="Named"/>): its number as its mnemonic for the first nine,
    /// 0 as the tenth's (<c>1&amp;0</c>), and the text alone after that; then
    /// <paramref name="shortcut"/>, if any, after a tab.
    /// </summary>
    public static string Numbered(int index, string text, string? shortcut = null) {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        var numbered = index switch {
            < NumberedCount - 1 => $"&{index + 1} {Escape(RightToLeftText.Show(text))}",
            NumberedCount - 1 => $"1&0 {Escape(RightToLeftText.Show(text))}",
            _ => Named(text),
        };
        return shortcut is null ? numbered : $"{numbered}\t{shortcut}";
    }
}
