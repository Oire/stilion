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
    /// null) and opens <paramref name="folders"/> (a check run's when null). Must be called on the
    /// GUI thread.
    /// </summary>
    public static MainWindow Build(CapturingAnnouncer? announcer = null, AppFolders? folders = null) {
        var captured = announcer ?? new CapturingAnnouncer();
        return new MainWindow(folders ?? AppFolders.ForCheckRun(), _ => captured);
    }
}
