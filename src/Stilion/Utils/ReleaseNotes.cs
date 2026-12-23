using System.Net;
using System.Text.RegularExpressions;

namespace Oire.Stilion.Utils;

/// <summary>
/// Release notes as plain text, for a read-only text box, which a screen reader reads line by line as any other
/// text. The appcast has them in Markdown, and could have them in HTML.
/// </summary>
/// <remarks>From SIC! (https://github.com/Oire/sic).</remarks>
internal static partial class ReleaseNotes {
    /// <summary>
    /// Markdown or HTML as plain text: emphasis, code marks and tags dropped, links as their text, headings as
    /// plain lines, and list items with a bullet.
    /// </summary>
    public static string ToPlainText(string notes) {
        ArgumentNullException.ThrowIfNull(notes);

        var text = notes.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (HtmlTag().IsMatch(text)) {
            text = BlockTag().Replace(text, "\n");
            text = ListItemTag().Replace(text, "\n- ");
            text = HtmlTag().Replace(text, String.Empty);
        }

        text = WebUtility.HtmlDecode(text);
        text = Link().Replace(text, "$1");
        text = Emphasis().Replace(text, "$2");
        text = Code().Replace(text, "$1");
        var lines = text.Split('\n').Select(static line => {
            var trimmed = Heading().Replace(line.Trim(), String.Empty);
            return ListItem().Replace(trimmed, "• ");
        });

        return BlankLines().Replace(String.Join('\n', lines), "\n\n").Trim();
    }

    [GeneratedRegex("<[a-zA-Z/!][^>]*>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"<\s*(br|/p|/div|/h[1-6]|/li|/ul|/ol)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"<\s*li\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListItemTag();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"(\*\*|__)(.+?)\1")]
    private static partial Regex Emphasis();

    [GeneratedRegex("`([^`]*)`")]
    private static partial Regex Code();

    [GeneratedRegex(@"^#{1,6}\s+")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^[-*+]\s+")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();
}
