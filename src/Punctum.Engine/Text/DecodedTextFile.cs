namespace Oire.Punctum.Engine.Text;

/// <summary>A text file as <see cref="TextFileDecoder"/> read it.</summary>
/// <param name="Text">
/// The file's text, every line ending as <c>\n</c> (<see cref="Utils.Constants.ControlText.LineBreak"/>).
/// </param>
/// <param name="Format">How the text was stored, to write it back the same way.</param>
/// <param name="Problems">What the user should hear of or be asked about; empty most of the time.</param>
public sealed record DecodedTextFile(string Text, TextFileFormat Format, IReadOnlyList<TextFileProblem> Problems) {
    /// <summary>Whether <see cref="Problems"/> holds <paramref name="problem"/>.</summary>
    public bool Has(TextFileProblem problem) => Problems.Contains(problem);
}
