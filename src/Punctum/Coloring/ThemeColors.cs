using System.Collections.ObjectModel;
using System.Globalization;
using TextMateSharp.Themes;

namespace Oire.Punctum.Coloring;

/// <summary>
/// Turns a token's TextMate scopes into the color a theme gives it, as a Win32 <c>COLORREF</c>
/// (<c>0x00BBGGRR</c>), the form the RichEdit control takes.
/// </summary>
/// <remarks>
/// A token's color is found as VS Code finds it: going from the outermost scope to the innermost,
/// each scope takes the first theme rule that matches it and its parents, and a rule with a
/// foreground replaces the color found so far. Text no rule colors gets the theme's
/// <see cref="DefaultForeground"/>. Results are cached by scope list, so each list is matched once.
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
    private readonly Dictionary<string, int> cache = new(StringComparer.Ordinal);

    /// <summary>Wraps <paramref name="theme"/>.</summary>
    /// <param name="theme">A theme loaded through <see cref="GrammarCatalog.LoadTheme"/>.</param>
    public ThemeColors(Theme theme) {
        ArgumentNullException.ThrowIfNull(theme);

        this.theme = theme;
        var guiColors = theme.GetGuiColorDictionary();
        DefaultForeground = ParseGuiColor(guiColors, EditorForegroundKey, FallbackForeground);
        DefaultBackground = ParseGuiColor(guiColors, EditorBackgroundKey, FallbackBackground);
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

    /// <summary>Finds the color of <paramref name="scopes"/> through the theme's rules.</summary>
    private int Match(IReadOnlyList<string> scopes) {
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
