using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// A gettext catalog or template read as text, so what msgfmt leaves out without a word, a fuzzy or an empty
/// entry, is seen. Obsolete entries (<c>#~</c>), which never ship, are left out.
/// </summary>
internal sealed partial class PoCatalog {
    private PoCatalog(IReadOnlyList<PoEntry> all) {
        Header = all.FirstOrDefault(static entry => entry.Text.Length == 0);
        Entries = [.. all.Where(static entry => entry.Text.Length > 0)];
        var forms = PluralCountPattern().Match(Header?.Translations[0] ?? String.Empty);
        PluralFormCount = forms.Success ? Int32.Parse(forms.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>The folder of the repository's catalogs, <c>src/Stilion/po</c>.</summary>
    public static string Folder { get; } = FindFolder();

    /// <summary>The template every catalog is made from.</summary>
    public static PoCatalog Template => Load(Path.Combine(Folder, "Stilion.pot"));

    /// <summary>The language of each catalog in <see cref="Folder"/>, by code; none until the first is added.</summary>
    public static IReadOnlyList<string> Languages { get; } = [
        .. Directory.EnumerateFiles(Folder, "*.po")
            .Select(static path => Path.GetFileNameWithoutExtension(path))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>The header, or null when there is none.</summary>
    public PoEntry? Header { get; }

    /// <summary>The strings, without the header.</summary>
    public IReadOnlyList<PoEntry> Entries { get; }

    /// <summary>How many plural forms the header says the language has, or null when it doesn't say.</summary>
    public int? PluralFormCount { get; }

    /// <summary>The repository's catalog for <paramref name="language"/>.</summary>
    public static PoCatalog For(string language) => Load(Path.Combine(Folder, language + ".po"));

    /// <summary>Reads the text of a catalog.</summary>
    public static PoCatalog Parse(string text) {
        List<PoEntry> entries = [];
        string? context = null, id = null, plural = null;
        List<StringBuilder> translations = [];
        var isFuzzy = false;
        StringBuilder? current = null;
        var keyword = String.Empty;

        void Keep() {
            switch (keyword) {
                case "msgctxt":
                    context = current!.ToString();
                    break;
                case "msgid":
                    id = current!.ToString();
                    break;
                case "msgid_plural":
                    plural = current!.ToString();
                    break;
            }
        }

        void End() {
            Keep();
            if (id is not null) {
                entries.Add(new PoEntry(context, id, plural, [.. translations.Select(static form => form.ToString())], isFuzzy));
            }

            (context, id, plural, isFuzzy, current, keyword) = (null, null, null, false, null, String.Empty);
            translations = [];
        }

        foreach (var line in text.ReplaceLineEndings("\n").Split('\n').Select(static line => line.Trim())) {
            if (line.StartsWith('#') || line.Length == 0) {
                // A comment comes before its entry, whether or not a blank line does.
                if (translations.Count > 0) {
                    End();
                }

                isFuzzy |= line.StartsWith("#,", StringComparison.Ordinal)
                    && line[2..].Split(',').Any(static flag => flag.Trim() == "fuzzy");
                continue;
            }

            if (line.StartsWith('"')) {
                current?.Append(Unquote(line));
                continue;
            }

            var next = line[..line.IndexOf(' ', StringComparison.Ordinal)];
            if (translations.Count > 0 && next is ("msgctxt" or "msgid")) {
                End();
            }

            Keep();
            keyword = next;
            current = new StringBuilder(Unquote(line[next.Length..].Trim()));
            if (keyword.StartsWith("msgstr", StringComparison.Ordinal)) {
                translations.Add(current);
            }
        }

        End();
        return new PoCatalog(entries);
    }

    private static PoCatalog Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>The text between the quotes, its escapes read: gettext's are C's.</summary>
    private static string Unquote(string quoted) => EscapePattern().Replace(quoted[1..^1], static match => match.Value[1] switch {
        'n' => "\n",
        't' => "\t",
        'r' => "\r",
        var other => other.ToString(),
    });

    private static string FindFolder() {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent) {
            if (File.Exists(Path.Combine(folder.FullName, "Stilion.slnx"))) {
                return Path.Combine(folder.FullName, "src", "Stilion", "po");
            }
        }

        throw new DirectoryNotFoundException("The tests don't run from inside the repository.");
    }

    [GeneratedRegex(@"\\.")]
    private static partial Regex EscapePattern();

    [GeneratedRegex(@"nplurals\s*=\s*(\d+)")]
    private static partial Regex PluralCountPattern();
}
