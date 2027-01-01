namespace Oire.Stilion.Services.Session;

/// <summary>A backup on disk, with what it was written with.</summary>
/// <param name="Tab">The tab as it was when its text was taken, <see cref="TabState.Backup"/> naming the backup.</param>
/// <param name="EditCount">
/// The page's <see cref="Ui.EditorPage.EditCount"/> then: the backup has the page's text while the page's count is still this.
/// </param>
internal sealed record WrittenBackup(TabState Tab, int EditCount);
