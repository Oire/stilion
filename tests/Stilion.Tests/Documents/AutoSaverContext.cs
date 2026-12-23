using Oire.Stilion.Documents;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;

namespace Oire.Stilion.Tests.Documents;

/// <summary>What an <see cref="AutoSaverTests"/> window has: the window, its timer, what it announced.</summary>
internal sealed record AutoSaverContext(MainWindow Window, ManualDelayTimer Timer, CapturingAnnouncer Announcer) {
    public AutoSaver Saver => Window.AutoSaver;

    public EditorPage Page => Window.Page;

    public string Message => Window.GetStatusText(StatusBarField.Message);
}
