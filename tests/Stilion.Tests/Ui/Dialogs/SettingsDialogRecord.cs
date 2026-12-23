using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// What a <see cref="SettingsDialogTests"/> dialog did: the settings, what it announced, the problems
/// it showed, the sections changed.
/// </summary>
internal sealed record SettingsDialogRecord(SettingsService Settings, CapturingAnnouncer Announcer) {
    public List<string> Problems { get; } = [];

    public List<SettingsSection> Changed { get; } = [];

    public string SettingsFile => Settings.FilePath;
}
