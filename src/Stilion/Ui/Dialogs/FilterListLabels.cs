namespace Oire.Stilion.Ui.Dialogs;

/// <summary>The texts of a <see cref="FilterListDialog"/>, translated.</summary>
/// <param name="Title">The dialog's title.</param>
/// <param name="Filter">The label of the filter box, with a mnemonic.</param>
/// <param name="List">The label of the list, with a mnemonic.</param>
/// <param name="ListName">The list's name for screen readers: its label's words alone.</param>
/// <param name="Action">The label of a button that does something with the selected item, with a mnemonic; null for none.</param>
internal sealed record FilterListLabels(string Title, string Filter, string List, string ListName, string? Action = null);
