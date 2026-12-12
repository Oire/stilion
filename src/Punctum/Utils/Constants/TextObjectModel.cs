namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// Values and interface IDs of RichEdit's Text Object Model, from <c>tom.h</c>.
/// </summary>
internal static class TextObjectModel {
    /// <summary>
    /// <c>tomSuspend</c> (<c>tom.h</c>): passed to <c>ITextDocument::Undo</c>, suspends undo
    /// collection.
    /// </summary>
    public const int Suspend = -9999995;

    /// <summary>
    /// <c>tomResume</c> (<c>tom.h</c>): passed to <c>ITextDocument::Undo</c>, resumes undo
    /// collection.
    /// </summary>
    public const int Resume = -9999994;

    /// <summary>
    /// <c>tomForward</c> (<c>tom.h</c>): as a character position, past the end of any story; TOM
    /// clamps it to the story's end.
    /// </summary>
    public const int Forward = 0x3FFFFFFF;

    /// <summary><c>IID_ITextDocument</c> (<c>tom.h</c>).</summary>
    public const string IidTextDocument = "8CC497C0-A1DF-11CE-8098-00AA0047BE5D";

    /// <summary><c>IID_ITextRange</c> (<c>tom.h</c>).</summary>
    public const string IidTextRange = "8CC497C2-A1DF-11CE-8098-00AA0047BE5D";

    /// <summary><c>IID_ITextFont</c> (<c>tom.h</c>).</summary>
    public const string IidTextFont = "8CC497C3-A1DF-11CE-8098-00AA0047BE5D";
}
