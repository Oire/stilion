namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// A question the user answers yes or no, such as "notes.bin looks like a binary file. Open it
/// anyway?", with its buttons. <see cref="QuestionDialog"/> asks it.
/// </summary>
/// <param name="Text">The question, in short sentences.</param>
/// <param name="Buttons">Its buttons, the one that answers no pressed by Escape.</param>
/// <param name="IsNoDefault">Whether Enter answers no: for a question whose yes loses something.</param>
internal sealed record Question(string Text, QuestionButtons Buttons, bool IsNoDefault = false);
