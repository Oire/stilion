using System.Globalization;
using System.Text;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>
/// What saving does to a text as its <c>.editorconfig</c> says: <c>trim_trailing_whitespace</c> and
/// <c>insert_final_newline</c>.
/// </summary>
/// <remarks>
/// Either set to <c>false</c> leaves the text as it is, as VS Code's and JetBrains' EditorConfig
/// support do: Stilion never takes away a final line break, nor adds whitespace.
/// </remarks>
public static class SaveTidier {
    /// <summary>
    /// The edits saving makes to <paramref name="text"/>, or null when it makes none: the spaces and
    /// tabs at the end of each line taken away, and a line break added at the end of a text that
    /// has anything in it and doesn't end with one.
    /// </summary>
    /// <param name="text">The text, its line breaks <c>\n</c> alone.</param>
    /// <param name="properties">What the <c>.editorconfig</c> files say about the file.</param>
    public static TidiedText? Tidy(string text, EditorConfigProperties properties) {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(properties);

        List<TextReplacement> edits = [];
        if (properties.TrimTrailingWhitespace == true) {
            var lineStart = 0;
            while (lineStart <= text.Length) {
                var lineEnd = text.IndexOf(ControlText.LineBreak, lineStart);
                if (lineEnd < 0) {
                    lineEnd = text.Length;
                }

                var trimmedEnd = lineEnd;
                while (trimmedEnd > lineStart && IsTrailingWhitespace(text[trimmedEnd - 1])) {
                    trimmedEnd--;
                }

                if (trimmedEnd < lineEnd) {
                    edits.Add(new TextReplacement(trimmedEnd, lineEnd - trimmedEnd, String.Empty));
                }

                lineStart = lineEnd + 1;
            }
        }

        if (properties.InsertFinalNewline == true) {
            var lastEnd = edits.Count > 0 && edits[^1].End == text.Length ? edits[^1].Start : text.Length;
            // An empty file stays empty, as the specification says, and so does one of whitespace alone.
            if (lastEnd > 0 && text[lastEnd - 1] != ControlText.LineBreak) {
                edits.Add(new TextReplacement(text.Length, 0, ControlText.LineBreak.ToString()));
            }
        }

        if (edits.Count == 0) {
            return null;
        }

        var start = edits[0].Start;
        var end = edits[^1].End;
        StringBuilder replaced = new();
        var position = start;
        foreach (var edit in edits) {
            replaced.Append(text, position, edit.Start - position).Append(edit.Text);
            position = edit.End;
        }

        return new TidiedText(new TextReplacement(start, end - start, replaced.ToString()), edits);
    }

    /// <summary>Whether <paramref name="character"/> is whitespace trimmed at a line's end: a space, a tab, or another space separator.</summary>
    private static bool IsTrailingWhitespace(char character) =>
        character is ' ' or '\t' || CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.SpaceSeparator;
}
