using System.Globalization;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>
/// What the <c>.editorconfig</c> files say about one file: every pair that applies to it, and the
/// properties Stilion knows read from them. A property is null when no file sets it, it was
/// <c>unset</c>, or its value isn't one the specification allows, or one Stilion can use: a width
/// over <see cref="MaximumColumns"/> columns.
/// </summary>
/// <remarks>
/// Values are read without regard to letter case. As the specification and its reference cores
/// say: <c>indent_style = tab</c> with no <c>indent_size</c> makes the indentation one tab wide; a
/// number of columns in <c>indent_size</c> is <c>tab_width</c> too unless <c>tab_width</c> says
/// otherwise; and <c>indent_size = tab</c> takes <c>tab_width</c>, or the editor's own tab width.
/// </remarks>
public sealed record EditorConfigProperties {
    /// <summary>
    /// The widest <c>indent_size</c> and <c>tab_width</c> taken, in columns. A <c>.editorconfig</c>
    /// comes with the folder opened, often a repository from anywhere, and the editor builds and
    /// measures a string as wide as the tab; a wider one is left unset, so the editor's own applies.
    /// </summary>
    public const int MaximumColumns = 64;

    /// <summary>What a file no <c>.editorconfig</c> says anything about has: nothing.</summary>
    public static EditorConfigProperties None { get; } = new();

    /// <summary>Every pair that applies, keys lowercased, values as the file wrote them.</summary>
    public IReadOnlyDictionary<string, string> Pairs { get; init; } = new Dictionary<string, string>();

    /// <summary><c>indent_style</c>.</summary>
    public IndentStyle? IndentStyle { get; init; }

    /// <summary><c>indent_size</c> as a number of columns.</summary>
    public int? IndentSize { get; init; }

    /// <summary>
    /// Whether <c>indent_size</c> is <c>tab</c> with no <c>tab_width</c> to give it a number: one
    /// level is as wide as the editor's own tab.
    /// </summary>
    public bool IsIndentSizeTab { get; init; }

    /// <summary><c>tab_width</c>, or a numeric <c>indent_size</c> when no <c>tab_width</c> is set.</summary>
    public int? TabWidth { get; init; }

    /// <summary><c>end_of_line</c>.</summary>
    public LineEnding? EndOfLine { get; init; }

    /// <summary>
    /// <c>charset</c>'s code page, as <see cref="CodePage"/> numbers them: <c>latin1</c>, <c>utf-8</c>,
    /// <c>utf-8-bom</c>, <c>utf-16be</c> or <c>utf-16le</c>.
    /// </summary>
    public int? CharsetCodePage { get; init; }

    /// <summary>
    /// Whether <c>charset</c> starts the file with a byte order mark: <c>utf-8-bom</c>, and UTF-16,
    /// whose byte order a file without one doesn't say.
    /// </summary>
    public bool CharsetHasByteOrderMark { get; init; }

    /// <summary><c>trim_trailing_whitespace</c>.</summary>
    public bool? TrimTrailingWhitespace { get; init; }

    /// <summary><c>insert_final_newline</c>.</summary>
    public bool? InsertFinalNewline { get; init; }

    /// <summary>Reads the properties from <paramref name="pairs"/>, every pair that applies to a file.</summary>
    /// <param name="pairs">The pairs, keys lowercased; none valued <c>unset</c>.</param>
    public static EditorConfigProperties From(IReadOnlyDictionary<string, string> pairs) {
        ArgumentNullException.ThrowIfNull(pairs);

        var style = Value(pairs, "indent_style") switch {
            "tab" => EditorConfig.IndentStyle.Tab,
            "space" => EditorConfig.IndentStyle.Space,
            _ => (IndentStyle?)null,
        };

        var indentSizeValue = Value(pairs, "indent_size");
        if (indentSizeValue is null && style == EditorConfig.IndentStyle.Tab) {
            indentSizeValue = "tab";
        }

        var isIndentSizeTab = indentSizeValue == "tab";
        var indentSize = isIndentSizeTab ? null : Columns(indentSizeValue);
        var tabWidth = pairs.ContainsKey("tab_width") ? Columns(Value(pairs, "tab_width")) : indentSize;
        if (isIndentSizeTab && tabWidth is not null) {
            indentSize = tabWidth;
            isIndentSizeTab = false;
        }

        (int CodePage, bool HasByteOrderMark)? charset = Value(pairs, "charset") switch {
            "latin1" => (CodePage.Latin1, false),
            "utf-8" => (CodePage.Utf8, false),
            "utf-8-bom" => (CodePage.Utf8, true),
            "utf-16be" => (CodePage.Utf16BigEndian, true),
            "utf-16le" => (CodePage.Utf16LittleEndian, true),
            _ => null,
        };

        return new EditorConfigProperties {
            Pairs = new Dictionary<string, string>(pairs, StringComparer.Ordinal),
            IndentStyle = style,
            IndentSize = indentSize,
            IsIndentSizeTab = isIndentSizeTab,
            TabWidth = tabWidth,
            EndOfLine = Value(pairs, "end_of_line") switch {
                "lf" => LineEnding.Lf,
                "crlf" => LineEnding.CrLf,
                "cr" => LineEnding.Cr,
                _ => null,
            },
            CharsetCodePage = charset?.CodePage,
            CharsetHasByteOrderMark = charset?.HasByteOrderMark ?? false,
            TrimTrailingWhitespace = Flag(Value(pairs, "trim_trailing_whitespace")),
            InsertFinalNewline = Flag(Value(pairs, "insert_final_newline")),
        };
    }

    /// <summary>
    /// The indentation these properties give, what they don't say taken from
    /// <paramref name="defaults"/>: its style, its size, and its tab width, which an
    /// <c>indent_size = tab</c> with no <c>tab_width</c> takes as well.
    /// </summary>
    public Indentation GetIndentation(Indentation defaults) {
        ArgumentNullException.ThrowIfNull(defaults);

        var tabWidth = TabWidth ?? defaults.TabWidth;
        var size = IndentSize ?? (IsIndentSizeTab ? tabWidth : defaults.Size);
        return new Indentation(IndentStyle ?? defaults.Style, size, tabWidth);
    }

    /// <summary>
    /// The format a new file is saved in: <paramref name="format"/> with <c>end_of_line</c>'s line
    /// ending and <c>charset</c>'s encoding, where these properties set them.
    /// </summary>
    public TextFileFormat ApplyToNewFile(TextFileFormat format) {
        ArgumentNullException.ThrowIfNull(format);

        var result = EndOfLine is { } lineEnding ? format with { LineEnding = lineEnding } : format;
        return CharsetCodePage is { } codePage
            ? result with { CodePage = codePage, HasByteOrderMark = CharsetHasByteOrderMark }
            : result;
    }

    /// <summary>The value of <paramref name="key"/>, lowercased, or null when it isn't there.</summary>
    private static string? Value(IReadOnlyDictionary<string, string> pairs, string key) =>
        pairs.TryGetValue(key, out var value) ? value.ToLowerInvariant() : null;

    /// <summary>A whole number of columns, 1 to <see cref="MaximumColumns"/>, or null for anything else.</summary>
    private static int? Columns(string? value) =>
        Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var columns)
            && columns is > 0 and <= MaximumColumns
            ? columns
            : null;

    /// <summary><c>true</c> or <c>false</c>, or null for anything else.</summary>
    private static bool? Flag(string? value) => value switch {
        "true" => true,
        "false" => false,
        _ => null,
    };
}
