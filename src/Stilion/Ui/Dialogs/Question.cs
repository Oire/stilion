namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// A question the user answers yes or no, such as "notes.bin looks like a binary file. Open it
/// anyway?", with its buttons' labels. <see cref="QuestionDialog"/> asks it.
/// </summary>
/// <param name="Text">The question, in short sentences.</param>
/// <param name="YesLabel">The label of the button that answers yes, with its mnemonic, such as "&amp;Open".</param>
/// <param name="NoLabel">The label of the button that answers no, which Escape presses, such as "Do&amp;n't Open".</param>
/// <param name="IsNoDefault">Whether Enter answers no: for a question whose yes loses something.</param>
internal sealed record Question(string Text, string YesLabel, string NoLabel, bool IsNoDefault = false);
