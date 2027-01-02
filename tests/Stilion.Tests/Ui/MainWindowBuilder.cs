using Oire.Stilion.Coloring;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Makes main windows for tests: announcing into a <see cref="CapturingAnnouncer"/>, never through
/// prism, and with the folders of the test run (<see cref="TestFolders"/>), under the temporary
/// folder, unless a test gives its own, so a test never touches the user's, nor a copy of Stilion
/// run apart.
/// </summary>
internal static class MainWindowBuilder {
    /// <summary>
    /// A main window, not shown, that announces into <paramref name="announcer"/> (a new one when
    /// null), opens <paramref name="folders"/> (the test run's when null), and reads
    /// <paramref name="settings"/> (the defaults, never loaded nor saved, when null), and colors
    /// through <paramref name="grammars"/> (a catalog of its own when null), and lists
    /// <paramref name="notifications"/> (a center of its own, with no Windows notifications, when null), and searches
    /// with the ripgrep <paramref name="ripgrep"/> finds (the one the repository pins when null). Must be called on the
    /// GUI thread.
    /// </summary>
    /// <remarks>The dialog of a file that opens slowly never shows, unless the test gives it a time (<see cref="Oire.Stilion.Documents.FileOpenings.Delay"/>).</remarks>
    public static MainWindow Build(
        CapturingAnnouncer? announcer = null,
        AppFolders? folders = null,
        SettingsService? settings = null,
        GrammarCatalog? grammars = null,
        NotificationCenter? notifications = null,
        RipgrepLocator? ripgrep = null,
        AssociationService? associations = null
    ) {
        var captured = announcer ?? new CapturingAnnouncer();
        var shown = folders ?? TestFolders.ForRun();
        var center = notifications ?? new NotificationCenter();
        // Its download would be refused before it asks any server.
        RipgrepController controller = new(
            new ToolDownloader(shown, isAllowed: static _ => false),
            center,
            ripgrep ?? TestRipgrep.Locator
        );
        MainWindow window = new(
            shown,
            settings ?? new SettingsService(shown),
            _ => captured,
            // Settings show and change these, never the user's.
            associations ?? FakeAssociationRegistry.CreateService(),
            grammars,
            center,
            ripgrep: controller
        ) {
            // Never the foreground.
            BringForward = static () => { },
        };
        // However long a busy computer takes to read a file, the dialog that says so comes only in a test that asks for it.
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
        return window;
    }

    /// <summary>
    /// Shows <paramref name="window"/> with the focus in its current editor, as
    /// <see cref="MainWindow.ShowWithEditorFocused"/> does, without making it the foreground window:
    /// the focus is the window's own, which the system gives a window in the background too.
    /// </summary>
    /// <remarks>
    /// A test run must never take the foreground: the user's keys and clicks would reach the test's
    /// window, and the user would lose their place. Call it on the GUI thread.
    /// </remarks>
    public static void ShowInBackground(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);

        window.ShowWithoutActivating();
        window.Tabs.FocusCurrent();
    }
}
