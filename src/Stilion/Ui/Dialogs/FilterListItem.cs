namespace Oire.Stilion.Ui.Dialogs;

/// <summary>An item of a <see cref="FilterListDialog"/>.</summary>
/// <param name="Text">What it's called, such as a file's name or a command's label with no mnemonic.</param>
/// <param name="Detail">What tells it from others or adds to it, such as a file's folder or a command's shortcut; null for nothing.</param>
/// <param name="Tag">What it stands for. The dialog knows an item again by it, with its texts, once the items change.</param>
internal sealed record FilterListItem(string Text, string? Detail = null, object? Tag = null) {
    /// <summary>
    /// What the filter is matched with: <see cref="Text"/>, unless something else is set, such as a file's path, so its
    /// folders match too.
    /// </summary>
    public string SearchedText { get; init; } = Text;
}
