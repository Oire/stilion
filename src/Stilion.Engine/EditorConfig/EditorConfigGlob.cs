using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>
/// A section name of an <c>.editorconfig</c> file, the glob that says which files the section is for,
/// matched as the EditorConfig specification (https://spec.editorconfig.org) and its reference cores
/// match it.
/// </summary>
/// <remarks>
/// <para>
/// <c>*</c> is any characters but <c>/</c>, <c>**</c> any characters, <c>?</c> one character but
/// <c>/</c>, <c>[seq]</c> and <c>[!seq]</c> one character in or not in <c>seq</c> (ranges such as
/// <c>a-z</c> included, every other character in it literal), <c>{s1,s2}</c> any of the strings,
/// nested or not, and <c>{n1..n2}</c> any whole number from <c>n1</c> to <c>n2</c>, written without
/// leading zeros. A backslash makes the character after it literal.
/// </para>
/// <para>
/// As the cores do: <c>{s1}</c>, with no comma, is the text <c>{s1}</c>, its insides still a
/// pattern; braces are literal when a glob's unescaped braces don't pair up; a <c>[</c> with a
/// <c>/</c> before its <c>]</c>, or with no <c>]</c>, is literal; and <c>/**/</c> matches a single
/// <c>/</c> too.
/// </para>
/// <para>
/// A glob with a <c>/</c> in it matches paths relative to the folder of its <c>.editorconfig</c>, a
/// leading <c>/</c> making no difference; any other matches a file name at any depth below it. A
/// glob ending in <c>/</c> matches no file. Matching takes letter case into account, as the cores
/// do, unless told otherwise. A glob that makes no valid pattern, such as <c>[z-a]</c>, matches nothing.
/// </para>
/// </remarks>
public sealed partial class EditorConfigGlob {
    /// <summary>How long one match may take before it's given up as no match.</summary>
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private readonly Regex? regex;
    private readonly List<(long Minimum, long Maximum)> numberRanges = [];

    /// <summary>Makes the glob of the section named <paramref name="pattern"/>.</summary>
    /// <param name="pattern">The section's name, between its square brackets.</param>
    /// <param name="ignoreCase">Whether letter case is ignored, for a use of these globs outside EditorConfig.</param>
    public EditorConfigGlob(string pattern, bool ignoreCase = false) {
        ArgumentNullException.ThrowIfNull(pattern);

        Pattern = pattern;
        // Matched against "/" and the path relative to the .editorconfig's folder.
        var full = pattern.Contains('/', StringComparison.Ordinal)
            ? "/" + (pattern.StartsWith('/') ? pattern[1..] : pattern)
            : "**/" + pattern;
        try {
            regex = new Regex(
                "^" + Translate(full, numberRanges) + @"\z",
                RegexOptions.CultureInvariant
                    | RegexOptions.Singleline
                    | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None),
                MatchTimeout
            );
        } catch (ArgumentException) {
            // Not a valid pattern, such as a range in reverse order: it matches nothing.
            regex = null;
        }
    }

    /// <summary>The section's name, as the file has it.</summary>
    public string Pattern { get; }

    /// <summary>Whether the glob makes a valid pattern; one that doesn't, such as <c>[z-a]</c>, matches nothing.</summary>
    public bool IsValid => regex is not null;

    /// <summary>
    /// Whether the glob matches <paramref name="relativePath"/>, a file's path relative to the folder
    /// of the glob's <c>.editorconfig</c>, its parts separated by <c>/</c>.
    /// </summary>
    public bool IsMatch(string relativePath) {
        ArgumentNullException.ThrowIfNull(relativePath);

        if (regex is null) {
            return false;
        }

        Match match;
        try {
            match = regex.Match("/" + relativePath);
        } catch (RegexMatchTimeoutException) {
            return false;
        }

        if (!match.Success) {
            return false;
        }

        for (var index = 0; index < numberRanges.Count; index++) {
            // A range in a choice the match didn't take, as {1..3} in {foo,{1..3}} for foo, has no number to check.
            if (match.Groups[index + 1] is { Success: true } number && !IsInRange(number.Value, numberRanges[index])) {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override string ToString() => Pattern;

    /// <summary>
    /// Whether <paramref name="number"/>, matched by a <c>{n1..n2}</c>, is a number in its range,
    /// written without leading zeros.
    /// </summary>
    private static bool IsInRange(string number, (long Minimum, long Maximum) range) {
        var digits = number.TrimStart('+', '-');
        if (digits.Length > 1 && digits[0] == '0') {
            return false;
        }

        return Int64.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            && value >= range.Minimum
            && value <= range.Maximum;
    }

    /// <summary>
    /// The regular expression for <paramref name="glob"/>, adding the range of each <c>{n1..n2}</c>,
    /// in order, to <paramref name="ranges"/>: each is the next capturing group.
    /// </summary>
    private static string Translate(string glob, List<(long Minimum, long Maximum)> ranges) {
        StringBuilder result = new();
        var areBracesPaired = CountUnescaped(glob, '{') == CountUnescaped(glob, '}');
        var braceLevel = 0;
        var index = 0;
        while (index < glob.Length) {
            var current = glob[index++];
            switch (current) {
                case '\\':
                    if (index < glob.Length) {
                        result.Append(Regex.Escape(glob[index++].ToString()));
                    } else {
                        result.Append(@"\\");
                    }

                    break;
                case '*':
                    if (index < glob.Length && glob[index] == '*') {
                        result.Append(".*");
                        while (index < glob.Length && glob[index] == '*') {
                            index++;
                        }
                    } else {
                        result.Append("[^/]*");
                    }

                    break;
                case '?':
                    result.Append("[^/]");
                    break;
                case '[':
                    index = TranslateBrackets(glob, index, result);
                    break;
                case '{':
                    index = TranslateBrace(glob, index, result, ranges, areBracesPaired, ref braceLevel);
                    break;
                case ',':
                    result.Append(braceLevel > 0 ? "|" : ",");
                    break;
                case '}':
                    if (braceLevel > 0) {
                        result.Append(')');
                        braceLevel--;
                    } else {
                        result.Append(@"\}");
                    }

                    break;
                case '/':
                    if (glob.AsSpan(index).StartsWith("**/", StringComparison.Ordinal)) {
                        // "a/**/b" matches "a/b" too.
                        result.Append("(?:/|/.*/)");
                        index += 3;
                    } else {
                        result.Append('/');
                    }

                    break;
                default:
                    result.Append(Regex.Escape(current.ToString()));
                    break;
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Translates the bracket expression whose <c>[</c> is just before <paramref name="index"/>, or
    /// the <c>[</c> alone, literal, when it has a <c>/</c> before its <c>]</c>, no <c>]</c>, or
    /// nothing in it.
    /// </summary>
    /// <returns>Where the glob goes on.</returns>
    private static int TranslateBrackets(string glob, int index, StringBuilder result) {
        var end = index;
        while (end < glob.Length && glob[end] != ']') {
            if (glob[end] == '/') {
                end = glob.Length;
                break;
            }

            end += glob[end] == '\\' ? 2 : 1;
        }

        var start = index;
        var isNegated = start < end && end < glob.Length && glob[start] is '!' or '^';
        if (isNegated) {
            start++;
        }

        if (end >= glob.Length || start == end) {
            result.Append(@"\[");
            return index;
        }

        result.Append(isNegated ? "[^" : "[");
        for (var position = start; position < end; position++) {
            var character = glob[position];
            var isEscaped = character == '\\' && position + 1 < end;
            if (isEscaped) {
                character = glob[++position];
            }

            // Only these say something in a set of a regular expression, which refuses a backslash before others, such as
            // "_". A dash makes a range, as in [a-z].
            if (character is '\\' or '[' or ']' or '^' || (character == '-' && isEscaped)) {
                result.Append('\\');
            }

            result.Append(character);
        }

        result.Append(']');
        return end + 1;
    }

    /// <summary>
    /// Translates what the <c>{</c> just before <paramref name="index"/> starts: a number range, a
    /// literal <c>{...}</c> with no comma, a choice when the glob's braces pair up, or a literal
    /// <c>{</c>.
    /// </summary>
    /// <returns>Where the glob goes on.</returns>
    private static int TranslateBrace(
        string glob,
        int index,
        StringBuilder result,
        List<(long Minimum, long Maximum)> ranges,
        bool areBracesPaired,
        ref int braceLevel
    ) {
        var end = index;
        var hasComma = false;
        while (end < glob.Length && glob[end] != '}') {
            if (glob[end] == ',') {
                hasComma = true;
                break;
            }

            end += glob[end] == '\\' ? 2 : 1;
        }

        if (!hasComma && end < glob.Length) {
            var inside = glob[index..end];
            if (NumberRange().Match(inside) is { Success: true } range
                && Int64.TryParse(range.Groups[1].Value, CultureInfo.InvariantCulture, out var minimum)
                && Int64.TryParse(range.Groups[2].Value, CultureInfo.InvariantCulture, out var maximum)) {
                ranges.Add((minimum, maximum));
                result.Append(@"([+-]?\d+)");
            } else {
                result.Append(@"\{").Append(Translate(inside, ranges)).Append(@"\}");
            }

            return end + 1;
        }

        if (areBracesPaired) {
            result.Append("(?:");
            braceLevel++;
        } else {
            result.Append(@"\{");
        }

        return index;
    }

    /// <summary>How many times <paramref name="character"/> is in <paramref name="glob"/> with no backslash before it.</summary>
    private static int CountUnescaped(string glob, char character) {
        var count = 0;
        for (var index = 0; index < glob.Length; index++) {
            if (glob[index] == '\\') {
                index++;
            } else if (glob[index] == character) {
                count++;
            }
        }

        return count;
    }

    /// <summary><c>{n1..n2}</c>'s insides: two whole numbers, each with an optional sign.</summary>
    [GeneratedRegex(@"^([+-]?\d+)\.\.([+-]?\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRange();
}
