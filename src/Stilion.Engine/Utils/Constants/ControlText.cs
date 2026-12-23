namespace Oire.Stilion.Engine.Utils.Constants;

/// <summary>
/// How the editor's text control gives its text, which the tokenizer, the change tracking and the
/// coloring split into lines, and which the Engine's text takes too.
/// </summary>
public static class ControlText {
    /// <summary>
    /// The line break: <c>\n</c> alone. The RichEdit control gives its text that way, never with
    /// <c>\r\n</c>, so a <c>\r</c> is an ordinary character.
    /// </summary>
    public const char LineBreak = '\n';

    /// <summary><see cref="LineBreak"/> as a string, for what takes one.</summary>
    public const string LineBreakText = "\n";
}
