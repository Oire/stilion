using System.Collections.ObjectModel;
using System.Globalization;
using TextMateSharp.Grammars;
using TextMateSharp.Themes;

namespace Oire.Stilion.Coloring;

/// <summary>
/// Turns a token's TextMate scopes into the color a theme gives it, as a Win32 <c>COLORREF</c>
/// (<c>0x00BBGGRR</c>), the form the RichEdit control takes.
/// </summary>
/// <remarks>
/// A token's color is found as VS Code finds it: going from the outermost scope to the innermost,
/// each scope takes the first theme rule that matches it and its parents, and a rule with a
/// foreground replaces the color found so far. Text no rule colors gets the theme's
/// <see cref="DefaultForeground"/>. Results are cached by scope list, so each list is matched once.
/// In high contrast (<see cref="ThemeColors(Theme, Int32, Int32, Double)"/>), the text and the
/// background are the system's, and a token color with too little contrast against the background
/// gives way to the text color.
/// </remarks>
internal sealed class ThemeColors {
    /// <summary>The theme's <c>colors</c> key for the editor's text color.</summary>
    private const string EditorForegroundKey = "editor.foreground";

    /// <summary>The theme's <c>colors</c> key for the editor's background color.</summary>
    private const string EditorBackgroundKey = "editor.background";

    /// <summary>Black, for a theme that doesn't name its editor text color.</summary>
    private const int FallbackForeground = 0x000000;

    /// <summary>White, for a theme that doesn't name its editor background color.</summary>
    private const int FallbackBackground = 0xFFFFFF;

    private readonly Theme theme;
    private readonly double minimumContrast;
    private readonly Dictionary<string, int> cache = new(StringComparer.Ordinal);

    /// <summary>Wraps <paramref name="theme"/>.</summary>
    /// <param name="theme">A theme loaded through <see cref="GrammarCatalog.ReadTheme(ThemeName)"/>.</param>
    public ThemeColors(Theme theme) {
        ArgumentNullException.ThrowIfNull(theme);

        this.theme = theme;
        var guiColors = theme.GetGuiColorDictionary();
        DefaultForeground = ParseGuiColor(guiColors, EditorForegroundKey, FallbackForeground);
        DefaultBackground = ParseGuiColor(guiColors, EditorBackgroundKey, FallbackBackground);
    }

    /// <summary>
    /// Wraps <paramref name="theme"/>'s token colors on <paramref name="background"/>, with
    /// <paramref name="foreground"/> for text no rule colors, as high contrast shows the editor in
    /// the system's window text and window colors: a token color whose contrast ratio against the
    /// background is under <paramref name="minimumContrast"/> becomes <paramref name="foreground"/>.
    /// </summary>
    /// <param name="theme">The theme whose token colors are used, a high contrast one.</param>
    /// <param name="foreground">The text color, a <c>COLORREF</c>.</param>
    /// <param name="background">The background color, a <c>COLORREF</c>.</param>
    /// <param name="minimumContrast">The lowest contrast ratio a token color keeps, such as WCAG's 4.5.</param>
    public ThemeColors(Theme theme, int foreground, int background, double minimumContrast) {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentOutOfRangeException.ThrowIfLessThan(minimumContrast, 1);

        this.theme = theme;
        this.minimumContrast = minimumContrast;
        DefaultForeground = foreground & 0xFFFFFF;
        DefaultBackground = background & 0xFFFFFF;
    }

    /// <summary>The theme's text color, for text no scope colors.</summary>
    public int DefaultForeground { get; }

    /// <summary>The theme's editor background color.</summary>
    public int DefaultBackground { get; }

    /// <summary>The color of a token with <paramref name="scopes"/>, outermost first, as TextMate gives them.</summary>
    /// <param name="scopes">The token's scopes, starting with the grammar's own (<c>source.cs</c>).</param>
    /// <returns>The color as a <c>COLORREF</c>; <see cref="DefaultForeground"/> when no rule colors it.</returns>
    public int GetColor(IReadOnlyList<string> scopes) {
        ArgumentNullException.ThrowIfNull(scopes);

        var key = String.Join(' ', scopes);
        if (!cache.TryGetValue(key, out var color)) {
            color = Match(scopes);
            cache.Add(key, color);
        }

        return color;
    }

    /// <summary>
    /// Parses a theme color, <c>#RGB</c>, <c>#RGBA</c>, <c>#RRGGBB</c> or <c>#RRGGBBAA</c>, into a
    /// <c>COLORREF</c>. Alpha is dropped: the control has no transparency to blend it with.
    /// </summary>
    /// <param name="value">The color as the theme writes it.</param>
    /// <param name="colorRef">The color as <c>0x00BBGGRR</c>, or 0 when it can't be parsed.</param>
    /// <returns>Whether <paramref name="value"/> is a color.</returns>
    public static bool TryParseColor(string? value, out int colorRef) {
        colorRef = 0;
        if (value is null || value.Length < 2 || value[0] != '#') {
            return false;
        }

        var hex = value.AsSpan(1);
        if (hex.Length is not (3 or 4 or 6 or 8)
            || !UInt32.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number)) {
            return false;
        }

        if (hex.Length is 4 or 8) {
            // Drop the alpha digits at the end.
            number >>= hex.Length == 4 ? 4 : 8;
        }

        uint red, green, blue;
        if (hex.Length <= 4) {
            // #RGB: each digit stands for itself twice, F for FF.
            red = ((number >> 8) & 0xF) * 0x11;
            green = ((number >> 4) & 0xF) * 0x11;
            blue = (number & 0xF) * 0x11;
        } else {
            red = (number >> 16) & 0xFF;
            green = (number >> 8) & 0xFF;
            blue = number & 0xFF;
        }

        colorRef = (int)(red | (green << 8) | (blue << 16));

        return true;
    }

    /// <summary>
    /// The contrast ratio of two colors as WCAG 2.2 defines it, from 1 (the same) to 21 (black and
    /// white): the lighter's relative luminance plus 0.05, over the darker's plus 0.05.
    /// </summary>
    /// <param name="first">A color as a <c>COLORREF</c>.</param>
    /// <param name="second">The other, as a <c>COLORREF</c>.</param>
    public static double ContrastRatio(int first, int second) {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>
    /// A color's relative luminance as WCAG 2.2 defines it, from 0 (black) to 1 (white): each sRGB
    /// channel made linear, weighted 0.2126 for red, 0.7152 for green and 0.0722 for blue.
    /// </summary>
    /// <param name="colorRef">The color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>).</param>
    public static double RelativeLuminance(int colorRef) =>
        (0.2126 * Linear(colorRef & 0xFF))
        + (0.7152 * Linear((colorRef >> 8) & 0xFF))
        + (0.0722 * Linear((colorRef >> 16) & 0xFF));

    /// <summary>An 8-bit sRGB channel made linear, as WCAG 2.2's relative luminance takes it.</summary>
    private static double Linear(int channel) {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    /// <summary>
    /// Finds the color of <paramref name="scopes"/> through the theme's rules, and in high contrast
    /// gives the text color in place of one with too little contrast.
    /// </summary>
    private int Match(IReadOnlyList<string> scopes) {
        var color = MatchRules(scopes);
        return minimumContrast > 0 && ContrastRatio(color, DefaultBackground) < minimumContrast
            ? DefaultForeground
            : color;
    }

    /// <summary>Finds the color of <paramref name="scopes"/> through the theme's rules.</summary>
    private int MatchRules(IReadOnlyList<string> scopes) {
        var color = DefaultForeground;
        var single = new string[1];
        for (var depth = 0; depth < scopes.Count; depth++) {
            single[0] = scopes[depth];
            foreach (var rule in theme.Match(single)) {
                if (!ParentsMatch(rule.parentScopes, scopes, depth)) {
                    continue;
                }

                // A rule with no color of its own leaves it to the less specific ones after it, as a
                // theme's rules inherit their parents' in VS Code: TextMateSharp gives Light+'s bare
                // keyword and keyword.other an empty rule first, then keyword's blue.
                if (rule.foreground > 0 && TryParseColor(theme.GetColor(rule.foreground), out var ruleColor)) {
                    color = ruleColor;
                    break;
                }
            }
        }

        return color;
    }

    /// <summary>
    /// Whether the parents a rule asks for (<c>source.php comment</c> asks for <c>source.php</c>)
    /// are, innermost first, among the scopes outside <paramref name="depth"/>.
    /// </summary>
    /// <param name="parentScopes">
    /// The rule's selector split at spaces, innermost first, as TextMateSharp stores it: the first
    /// is the scope the rule is for, and the rest are its parents. Null for a selector of one scope.
    /// </param>
    /// <param name="scopes">The token's scopes, outermost first.</param>
    /// <param name="depth">The index of the scope the rule matched.</param>
    private static bool ParentsMatch(List<string>? parentScopes, IReadOnlyList<string> scopes, int depth) {
        if (parentScopes is null || parentScopes.Count <= 1) {
            return true;
        }

        var wanted = 1;
        for (var index = depth - 1; index >= 0; index--) {
            if (ScopeMatches(scopes[index], parentScopes[wanted])) {
                wanted++;
                if (wanted == parentScopes.Count) {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="scope"/> is <paramref name="selector"/> or one of its children, as a
    /// TextMate selector matches a scope. The smoke check judges scopes by it too.
    /// </summary>
    internal static bool ScopeMatches(string scope, string selector) =>
        scope.Length == selector.Length
            ? String.Equals(scope, selector, StringComparison.Ordinal)
            : scope.Length > selector.Length
                && scope[selector.Length] == '.'
                && scope.StartsWith(selector, StringComparison.Ordinal);

    /// <summary>Reads one of the theme's <c>colors</c>, or <paramref name="fallback"/> when it's missing.</summary>
    private static int ParseGuiColor(ReadOnlyDictionary<string, string> guiColors, string key, int fallback) =>
        guiColors.TryGetValue(key, out var value) && TryParseColor(value, out var color) ? color : fallback;
}
