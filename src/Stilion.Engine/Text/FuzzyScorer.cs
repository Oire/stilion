using System.Globalization;
using System.Text;

namespace Oire.Stilion.Engine.Text;

/// <summary>
/// Scores one pattern against one text after another, for <see cref="FuzzyMatcher"/>, whose rules it follows, in
/// buffers it keeps from one text to the next.
/// </summary>
/// <remarks>
/// Of all the ways the pattern fits a text, the one with the highest score is found, by filling a table with a row for
/// each of the pattern's characters and a column for each of the text's. A character is a whole code point here, so a
/// surrogate pair matches, or not, as one. Not safe to use from two threads at once.
/// </remarks>
internal sealed class FuzzyScorer {
    /// <summary>What each character matched is worth.</summary>
    private const int Matched = 16;

    /// <summary>What a character is worth on top when it follows the one matched before it.</summary>
    private const int Consecutive = 9;

    /// <summary>What a character is worth on top at the start of the text, or of a folder's or the file's name.</summary>
    private const int NameStart = 10;

    /// <summary>What a character is worth on top at the start of a word, after a space or punctuation.</summary>
    private const int WordStart = 8;

    /// <summary>What a character is worth on top at the start of a hump, such as "W" in "MainWindow".</summary>
    private const int HumpStart = 7;

    /// <summary>What a character of the file's name is worth on top when others are among the folders.</summary>
    private const int InName = 4;

    /// <summary>What each character left out between two that match takes away.</summary>
    private const int Gap = 1;

    /// <summary>What a match within the file's name alone is worth on top: more than any other match can be.</summary>
    private const int WholeInName = 1 << 24;

    /// <summary>What a match of the file's whole name is worth on top.</summary>
    private const int WholeName = 100;

    /// <summary>What a match of the file's whole name but its extension is worth on top.</summary>
    private const int WholeNameWithoutExtension = 50;

    /// <summary>The score of what can't be: so low that nothing added to it makes it a match's.</summary>
    private const int None = Int32.MinValue / 2;

    private readonly int[] pattern;

    /// <summary>The text's characters, folded (<see cref="Fold"/>), <see cref="length"/> of them.</summary>
    private int[] characters = new int[128];

    /// <summary>Where each of <see cref="characters"/> starts in the text, then the text's length.</summary>
    private int[] positions = new int[129];

    /// <summary>What each of <see cref="characters"/> is worth on top for where it is.</summary>
    private int[] bonuses = new int[128];

    /// <summary>
    /// The table's best scores: of the pattern up to a row's character, that one matched at a column's character of
    /// the text exactly.
    /// </summary>
    private int[] endings = new int[1_024];

    /// <summary>The same, matched at that column or before it, less the characters left out since.</summary>
    private int[] bests = new int[1_024];

    private int length;

    /// <summary>The first of <see cref="characters"/> the table has a column for: the file name's, or the text's.</summary>
    private int first;

    /// <summary>The column of the match's last character.</summary>
    private int end;

    /// <summary>Makes a scorer of <paramref name="pattern"/>, its spaces left out.</summary>
    public FuzzyScorer(string pattern) =>
        this.pattern = [.. pattern.EnumerateRunes().Where(static rune => !Rune.IsWhiteSpace(rune)).Select(static rune => Fold(rune))];

    /// <summary>Whether the pattern has nothing to match, so everything does.</summary>
    public bool IsEmpty => pattern.Length == 0;

    /// <summary>The score of the pattern in <paramref name="text"/>, or null when it doesn't match.</summary>
    public int? Score(string text) {
        if (IsEmpty) {
            return 0;
        }

        if (!Read(text, out var nameStart)) {
            return null;
        }

        var isInName = IsWithin(nameStart);
        first = isInName ? nameStart : 0;
        ReadBonuses(text, nameStart, isInName);
        var score = FillTable();
        return isInName ? score + WholeInName + ScoreWholeName(nameStart) : score;
    }

    /// <summary>Where the pattern matched the last text <see cref="Score"/> was given, which it matched.</summary>
    public IReadOnlyList<Range> FindRanges() {
        if (IsEmpty) {
            return [];
        }

        var width = length - first;
        var matched = new int[pattern.Length];
        var column = end;
        for (var row = pattern.Length - 1; row >= 0; row--) {
            matched[row] = first + column;
            if (row == 0) {
                break;
            }

            // The way FillTable came to this score, back to the character before.
            var before = ((row - 1) * width) + column - 1;
            var score = endings[(row * width) + column] - Matched;
            column--;
            if (endings[before] + Math.Max(bonuses[matched[row]], Consecutive) != score) {
                while (endings[before] != bests[before]) {
                    before--;
                    column--;
                }
            }
        }

        List<Range> ranges = [];
        for (var index = 0; index < matched.Length; index++) {
            var from = matched[index];
            while (index + 1 < matched.Length && matched[index + 1] == matched[index] + 1) {
                index++;
            }

            ranges.Add(positions[from]..positions[matched[index] + 1]);
        }

        return ranges;
    }

    /// <summary>
    /// Reads <paramref name="text"/> into <see cref="characters"/>, and says whether the pattern's are among them in
    /// order, which most texts already fail.
    /// </summary>
    private bool Read(string text, out int nameStart) {
        if (characters.Length < text.Length) {
            characters = new int[text.Length * 2];
            positions = new int[characters.Length + 1];
            bonuses = new int[characters.Length];
        }

        nameStart = 0;
        length = 0;
        var found = 0;
        for (var position = 0; position < text.Length; position++) {
            positions[length] = position;
            int character = text[position];
            if (character < 0x80) {
                character = FoldAscii(character);
            } else if (Rune.TryGetRuneAt(text, position, out var rune)) {
                character = Fold(rune);
                position += rune.Utf16SequenceLength - 1;
            }

            characters[length++] = character;
            if (character == '/') {
                nameStart = length;
            }

            if (found < pattern.Length && character == pattern[found]) {
                found++;
            }
        }

        positions[length] = text.Length;
        return found == pattern.Length;
    }

    /// <summary>Whether the pattern's characters are all there in order from <paramref name="start"/> on.</summary>
    private bool IsWithin(int start) {
        var found = 0;
        for (var index = start; index < length && found < pattern.Length; index++) {
            if (characters[index] == pattern[found]) {
                found++;
            }
        }

        return found == pattern.Length;
    }

    /// <summary>Fills <see cref="bonuses"/> from <see cref="first"/> on.</summary>
    private void ReadBonuses(string text, int nameStart, bool isInName) {
        var previous = first == 0 ? UnicodeCategory.SpaceSeparator : Categorize(text, first - 1);
        var category = first < length ? Categorize(text, first) : default;
        for (var index = first; index < length; index++) {
            var next = index + 1 < length ? Categorize(text, index + 1) : UnicodeCategory.SpaceSeparator;
            var bonus = 0;
            if (index == 0 || characters[index - 1] == '/') {
                bonus = NameStart;
            } else if (IsInWord(category)) {
                if (!IsInWord(previous)) {
                    bonus = WordStart;
                } else if (category == UnicodeCategory.UppercaseLetter
                    ? previous != UnicodeCategory.UppercaseLetter || next == UnicodeCategory.LowercaseLetter
                    : category == UnicodeCategory.DecimalDigitNumber && previous != category) {
                    bonus = HumpStart;
                }
            }

            bonuses[index] = !isInName && index >= nameStart ? bonus + InName : bonus;
            previous = category;
            category = next;
        }
    }

    /// <summary>
    /// Fills the table for the text from <see cref="first"/> on, and gives the best score of the whole pattern, which
    /// ends at <see cref="end"/>.
    /// </summary>
    private int FillTable() {
        var width = length - first;
        var size = pattern.Length * width;
        if (endings.Length < size) {
            endings = new int[size * 2];
            bests = new int[size * 2];
        }

        var text = characters.AsSpan(first, width);
        var extra = bonuses.AsSpan(first, width);
        for (var row = 0; row < pattern.Length; row++) {
            var character = pattern[row];
            var ending = endings.AsSpan(row * width, width);
            var best = bests.AsSpan(row * width, width);
            var endingBefore = row == 0 ? default : endings.AsSpan((row - 1) * width, width);
            var bestBefore = row == 0 ? default : bests.AsSpan((row - 1) * width, width);
            var running = None;
            for (var column = 0; column < width; column++) {
                var score = None;
                if (text[column] == character) {
                    if (row == 0) {
                        score = Matched + extra[column];
                    } else if (column > 0) {
                        score = Matched + Math.Max(
                            bestBefore[column - 1] + extra[column],
                            endingBefore[column - 1] + Math.Max(extra[column], Consecutive)
                        );
                    }
                }

                running = Math.Max(running - Gap, score);
                ending[column] = score;
                best[column] = running;
            }
        }

        var last = endings.AsSpan((pattern.Length - 1) * width, width);
        end = 0;
        for (var column = 1; column < width; column++) {
            if (last[column] > last[end]) {
                end = column;
            }
        }

        return last[end];
    }

    /// <summary>What it's worth that the pattern is the file's name from beginning to end, or up to its extension.</summary>
    private int ScoreWholeName(int nameStart) {
        var name = characters.AsSpan(nameStart, length - nameStart);
        if (!name.StartsWith(pattern)) {
            return 0;
        }

        return name.Length == pattern.Length ? WholeName
            : name.LastIndexOf('.') == pattern.Length ? WholeNameWithoutExtension
            : 0;
    }

    private UnicodeCategory Categorize(string text, int index) =>
        CharUnicodeInfo.GetUnicodeCategory(text, positions[index]);

    /// <summary>Whether a character is a letter, a digit or a mark on a letter, such as a Hebrew point, not what words end at.</summary>
    private static bool IsInWord(UnicodeCategory category) => category <= UnicodeCategory.OtherNumber;

    /// <summary>What a character is compared by: its capital, by .NET's ordinal rules, and <c>/</c> for <c>\</c>.</summary>
    private static int Fold(Rune rune) => rune.IsAscii ? FoldAscii(rune.Value) : Rune.ToUpperInvariant(rune).Value;

    private static int FoldAscii(int character) => character switch {
        >= 'a' and <= 'z' => character - ('a' - 'A'),
        '\\' => '/',
        _ => character,
    };
}
