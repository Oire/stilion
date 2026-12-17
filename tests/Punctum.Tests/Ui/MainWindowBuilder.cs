using Oire.Punctum.Services;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// Makes main windows for tests: announcing into a <see cref="CapturingAnnouncer"/>, never through
/// prism, and with the folders of a check run, under the temporary folder, unless a test gives its
/// own, so a test never touches the user's.
/// </summary>
internal static class MainWindowBuilder {
    /// <summary>
    /// A main window, not shown, that announces into <paramref name="announcer"/> (a new one when
    /// null), opens <paramref name="folders"/> (a check run's when null), and reads
    /// <paramref name="settings"/> (the defaults, never loaded nor saved, when null). Must be called
    /// on the GUI thread.
    /// </summary>
    public static MainWindow Build(
        CapturingAnnouncer? announcer = null,
        AppFolders? folders = null,
        SettingsService? settings = null
    ) {
        var captured = announcer ?? new CapturingAnnouncer();
        var shown = folders ?? AppFolders.ForCheckRun();
        return new MainWindow(shown, settings ?? new SettingsService(shown), _ => captured);
    }
}
