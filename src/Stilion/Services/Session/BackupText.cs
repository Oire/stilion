namespace Oire.Stilion.Services.Session;

/// <summary>A tab's unsaved text to keep in its backup, as the session took it with the tab.</summary>
/// <param name="Backup">The backups of the tab's page.</param>
/// <param name="Text">
/// The text, its line breaks <c>\n</c>, as the editor holds it; null when its backup has it already, or there was too little
/// memory to take it.
/// </param>
/// <param name="EditCount">The page's <see cref="Ui.EditorPage.EditCount"/> when it was taken.</param>
internal sealed record BackupText(PageBackup Backup, string? Text, int EditCount);
