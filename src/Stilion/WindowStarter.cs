using Oire.Stilion.Services;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Ui;
using Serilog;
using WxKit;

namespace Oire.Stilion;

/// <summary>
/// Opens the main windows at startup: those the session kept, each shown once its place, folder and
/// current tab are back while its other tabs come back behind it, or else one new window; then what
/// the command line asks for, and what each copy started later hands over (<see cref="Router"/>),
/// both only once every window is back. When the last window goes, the router stops taking requests,
/// the session is disposed, and <c>closed</c> runs.
/// </summary>
/// <remarks>
/// The windows are made and shown through what <see cref="Program"/> gives, so tests make them in the
/// background. Every member must be called on the GUI thread.
/// </remarks>
internal sealed class WindowStarter {
    private readonly Func<MainWindow> createWindow;
    private readonly Action<MainWindow> show;
    private readonly SessionService? session;
    private readonly Action closed;
    private readonly Action? idle;
    private readonly ILogger logger;
    private readonly TaskCompletionSource restored = new();
    private int openWindows;

    /// <summary>Opens windows with <paramref name="createWindow"/>, shown with <paramref name="show"/>.</summary>
    /// <param name="createWindow">Makes a main window, not shown.</param>
    /// <param name="show">Shows a main window with the focus in its editor.</param>
    /// <param name="session">What keeps the session; null when none is kept.</param>
    /// <param name="closed">Runs once the last window went, after the session is disposed.</param>
    /// <param name="idle">
    /// Runs when a window is idle, whatever opened it, so it goes on while any window is left; null for nothing.
    /// </param>
    /// <param name="logger">Where a window that couldn't be restored is logged; Serilog's shared logger when null.</param>
    public WindowStarter(
        Func<MainWindow> createWindow,
        Action<MainWindow> show,
        SessionService? session,
        Action closed,
        Action? idle = null,
        ILogger? logger = null
    ) {
        ArgumentNullException.ThrowIfNull(createWindow);
        ArgumentNullException.ThrowIfNull(show);
        ArgumentNullException.ThrowIfNull(closed);

        this.createWindow = createWindow;
        this.show = show;
        this.session = session;
        this.closed = closed;
        this.idle = idle;
        this.logger = (logger ?? Log.Logger).ForContext<WindowStarter>();
        Router = new CommandLineRouter(
            () => {
                var window = createWindow();
                Follow(window);
                show(window);
                return window;
            },
            restored.Task
        );
    }

    /// <summary>
    /// What opens the command line's folders and files, and those copies started later hand over,
    /// once every window is back (<see cref="Restored"/>).
    /// </summary>
    public CommandLineRouter Router { get; }

    /// <summary>
    /// Completes once every window is back, every tab included, but for those of the largest files
    /// (<see cref="MainWindow.RestoreAsync"/>), which nothing waits for.
    /// </summary>
    public Task Restored => restored.Task;

    /// <summary>
    /// Opens the windows the session kept, or one new window, and routes <paramref name="commandLine"/>
    /// (<see cref="CommandLineRouter.CreateMessage"/>) once they're back; null when it asks for nothing.
    /// </summary>
    public void Start(IReadOnlyList<string>? commandLine) {
        OpenMainWindows();
        if (commandLine is not null) {
            _ = Router.RouteAsync(commandLine);
        }
    }

    /// <summary>
    /// Keeps <paramref name="opened"/>'s session and gives it to the router, as every window File, New
    /// Window opens from it; the last one to go ends what the windows needed.
    /// </summary>
    private void Follow(MainWindow opened) {
        openWindows++;
        session?.Attach(opened);
        Router.Add(opened);
        opened.WindowOpened += (_, another) => Follow(another);
        if (idle is not null) {
            opened.Idle += (_, e) => {
                e.Skip();
                idle();
            };
        }

        opened.Disposed += (_, _) => {
            if (--openWindows == 0) {
                // Exiting: what a copy hands over from now on would be lost, so the next copy
                // started is the first, once the session is written.
                Router.Close();
                session?.Dispose();
                closed();
            }
        };
    }

    /// <summary>
    /// Opens the main windows the session kept, each shown once its current tab is back, or else one
    /// new window; completes <see cref="Restored"/> once every window is back, every tab included.
    /// </summary>
    private void OpenMainWindows() {
        var state = session?.Load();
        if (state is not { Windows.Count: > 0 }) {
            var window = createWindow();
            Follow(window);
            show(window);
            restored.SetResult();
            return;
        }

        // Nothing is backed up until every window is back: the tabs not yet restored need their
        // backups, and a session written meanwhile, as when the user exits, keeps them.
        session!.IsRestoring = true;
        List<(MainWindow Window, WindowState State)> restoring = [];
        foreach (var windowState in state.Windows) {
            var window = createWindow();
            Follow(window);
            session.ExpectRestore(window, windowState);
            restoring.Add((window, windowState));
        }

        Application.Post(async () => {
            // Each window's whole restore, its largest files included.
            List<Task> whole = [];
            try {
                foreach (var (window, windowState) in restoring) {
                    TaskCompletionSource rest = new();
                    var before = whole.LastOrDefault() ?? Task.CompletedTask;
                    whole.Add(RestoreAsync(window, windowState, async () => {
                        rest.SetResult();
                        await restored.Task;
                        // One such file at a time: each takes much memory.
                        await before.ConfigureAwait(
                            ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext
                        );
                    }));
                    await Task.WhenAny(whole[^1], rest.Task);
                }
            } finally {
                // Unless large files are still to come.
                session.IsRestoring = whole.Exists(static restore => !restore.IsCompleted);
                restored.SetResult();
            }

            try {
                await Task.WhenAll(whole);
            } finally {
                session.IsRestoring = false;
            }
        });
    }

    /// <summary>
    /// Restores <paramref name="window"/> as the session kept it, showing it once its current tab is
    /// back, while the other tabs come back behind it; shown even when restoring failed, which is
    /// logged.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="state">What the session kept of it.</param>
    /// <param name="largeAfter">What its largest files wait for, once the rest is back.</param>
    private async Task RestoreAsync(MainWindow window, WindowState state, Func<Task> largeAfter) {
        var isShown = false;
        void Show() {
            if (!isShown && !window.IsDisposed) {
                isShown = true;
                // The user works in it from now on, even if its restore failed before any tab was back.
                session?.RestoreProgressOf(window)?.Begin();
                show(window);
            }
        }

        try {
            await window.RestoreAsync(state, Show, largeAfter);
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            logger.Error(ex, "App startup: unable to restore a window of the session");
        } finally {
            Show();
        }
    }
}
