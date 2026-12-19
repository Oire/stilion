namespace Oire.Punctum.Services.Session;

/// <summary>A tab's unsaved text to write to its backup, as the session took it.</summary>
/// <param name="FileName">The backup's name in the session's <c>backups</c> folder.</param>
/// <param name="Text">The text, its line breaks <c>\n</c>, as the editor holds it.</param>
/// <param name="EditCount">
/// The page's <see cref="Ui.EditorPage.EditCount"/> when the text was taken: the backup is up to date
/// while the page's count is still this.
/// </param>
internal sealed record BackupText(string FileName, string Text, int EditCount);
