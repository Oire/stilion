using System.Diagnostics;
using Oire.Punctum.Measuring;
using Oire.Punctum.Services;
using Oire.Punctum.Services.Session;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils;
using Serilog;
using WxKit;
using App = Oire.Punctum.Utils.Constants.App;
using CommandLine = Oire.Punctum.Utils.Constants.CommandLine;
using ExitCode = Oire.Punctum.Utils.Constants.ExitCode;

namespace Oire.Punctum;

internal static class Program {
    /// <summary>
    /// The main entry point for the application.
    /// </summary>
    /// <param name="args">
    /// The command line: <c>--smoke</c> runs the smoke check (see <see cref="Smoke"/>) inside the
    /// event loop and exits with its result, writing a failure to <c>%TEMP%\punctum-smoke.txt</c>.
    /// <c>--measure-coloring --out &lt;file&gt;</c> measures coloring (see
    /// <see cref="ColoringMeasurer"/>), writes the measurements to the file and exits, writing a
    /// failure to <c>%TEMP%\punctum-measure-coloring.txt</c>. Both log to
    /// <c>%TEMP%\Oire\Punctum\logs</c> rather than the user's logs folder. Any other argument is a
    /// folder or a file to open, <c>&lt;file&gt;[:line[:column]]</c> (<see cref="StartupOptions.ResolvePath"/>),
    /// in the copy already running if there's one (<see cref="CommandLineRouter"/>): this copy then
    /// hands it the command line and exits with <see cref="ExitCode.Success"/> at once.
    /// <c>--instance &lt;name&gt;</c> runs a Punctum apart from the one in use, its files in the
    /// temporary folder.
    /// </param>
    [STAThread]
    private static int Main(string[] args) {
        var options = StartupOptions.Parse(args);

        // Before anything else, so a copy started while another runs hands over its command line, with
        // the current folder its paths resolve against, and exits at once: no log, no settings, no
        // window, no prism. A check run never claims.
        var commandLine = CommandLineRouter.CreateMessage(Environment.CurrentDirectory, options.Paths);
        SingleInstance? instance = null;
        Exception? claimFailure = null;
        if (!options.IsCheckRun) {
            try {
                instance = SingleInstance.Claim(options.InstanceName ?? App.InstanceName, commandLine);
                if (instance is null) {
                    Debug.WriteLine("App startup: the running copy took the command line");
                    return ExitCode.Success;
                }
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
                // Another copy runs, but didn't answer: this one runs on its own, keeping no session.
                claimFailure = ex;
            }
        }

        // Logging first, so everything after it can be logged. A check run, and a Punctum apart from
        // the one in use, log to the temporary folder, never to the user's logs.
        var folders = options.IsCheckRun || options.IsSeparateInstance ? AppFolders.ForCheckRun() : AppFolders.ForUser();
        try {
            LoggingService.Start(folders);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // The app runs on without a log rather than not at all.
            Debug.WriteLine($"App startup: unable to start logging: {ex}");
        }

        if (claimFailure is not null) {
            Log.Warning(claimFailure, "App startup: another copy is running but didn't answer; this one keeps no session");
        }

        // Exceptions on a background thread or in a dropped Task do not reach the try/catch
        // below; without these two handlers they vanish with no trace.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            if (e.ExceptionObject is Exception ex) {
                Log.Fatal(ex, "Unhandled exception on a background thread");
            }

            // The process ends after this.
            if (e.IsTerminating) {
                LoggingService.Stop();
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) => {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        // Read once, before the window: a missing or broken file gives the defaults, logged.
        SettingsService settings = new(folders);
        settings.Load();

        // An exception thrown by an event handler on the GUI thread is logged and the event loop
        // goes on, rather than taking the app down.
        Application.UnhandledException += (_, e) => {
            Log.Error(e.Exception, "Unhandled exception on the GUI thread");
            e.Handled = true;
        };

        var runResult = ExitCode.Error;
        try {
            Log.Information(
                "App startup: version={Version} smoke={IsSmoke} measureColoring={IsMeasuringColoring}",
                typeof(Program).Assembly.GetName().Version,
                options.IsSmoke,
                options.IsMeasuringColoring
            );

            var loopResult = Application.Run(() => {
                if (options.IsSmoke) {
                    // Inside the event loop, as the window needs it, once the loop has started.
                    Application.Post(() => {
                        try {
                            runResult = Smoke.Run(
                                Smoke.BuiltInExpectations,
                                Path.Combine(Path.GetTempPath(), CommandLine.SmokeFailureFileName)
                            );
                        } finally {
                            Application.Exit();
                        }
                    });
                    return;
                }

                if (options.IsMeasuringColoring) {
                    Application.Post(async () => {
                        try {
                            runResult = await ColoringMeasurer.RunAsync(
                                MeasuringOptions.Budgets,
                                options.OutputPath,
                                Path.Combine(Path.GetTempPath(), CommandLine.MeasureColoringFailureFileName)
                            );
                        } finally {
                            Application.Exit();
                        }
                    });
                    return;
                }

                // Before any window, whose text is translated as it's made: a new language takes a new start.
                InterfaceLanguages.Apply(settings.Current.General.InterfaceLanguage);
                // Menus, dialogs and the frame follow Windows' light or dark setting, as the editor's
                // theme does; Windows applications don't unless they ask.
                Application.SetAppearance(Appearance.System);
                // Only the copy that holds the instance keeps the session: it alone hears the copies
                // started after it, so no other writes over its backups.
                var session = instance is null ? null : CreateSession(folders);
                StartWindows(
                    folders,
                    settings,
                    session,
                    options.Paths.Count > 0 ? commandLine : null,
                    instance,
                    () => instance = null
                );
            });

            var exitCode = options.GetExitCode(loopResult, runResult);
            Log.Information("App shutdown: exit code {ExitCode}", exitCode);

            return exitCode;
        } catch (Exception ex) {
            Log.Fatal(ex, "App startup: unable to initialize the application");

            return ExitCode.Error;
        } finally {
            instance?.Dispose();
            LoggingService.Stop();
        }
    }

    /// <summary>
    /// What keeps the session for hot exit and restore, in the local folder; null when its folder can't
    /// be made, which is logged: then closing a window asks to save, as before hot exit. Must be called
    /// on the GUI thread.
    /// </summary>
    private static SessionService? CreateSession(AppFolders folders) {
        try {
            SessionService session = new(folders);
            // Windows ends the process once WM_ENDSESSION is handled, past the end of Main.
            session.SessionEnded += (_, _) => LoggingService.Stop();
            return session;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Log.Error(ex, "App startup: unable to create the session folder; no session is kept");
            return null;
        }
    }

    /// <summary>
    /// Opens the main windows: those the session kept, each shown with the focus in its editor once its
    /// place, folder and current tab are back, the other tabs coming back behind it, or else one new
    /// window; then what the command line asks for (<paramref name="commandLine"/>), and what each copy
    /// started later hands over through <paramref name="instance"/> (<see cref="CommandLineRouter"/>).
    /// The windows announce through the
    /// app's one <see cref="PrismAnnouncer"/>, which every window File, New Window or the command line
    /// opens shares, and which goes, with the session and the instance, with the last of them. Must be
    /// called on the GUI thread.
    /// </summary>
    /// <param name="folders">The app's folders.</param>
    /// <param name="settings">The settings, which every window shares.</param>
    /// <param name="session">What keeps the session; null when none is kept.</param>
    /// <param name="commandLine">
    /// This copy's command line as <see cref="CommandLineRouter.CreateMessage"/> makes it; null when it
    /// asks to open nothing.
    /// </param>
    /// <param name="instance">What hears the copies started later; null when this copy doesn't.</param>
    /// <param name="released">Called once <paramref name="instance"/> is disposed, with the last window.</param>
    private static void StartWindows(
        AppFolders folders,
        SettingsService settings,
        SessionService? session,
        IReadOnlyList<string>? commandLine,
        SingleInstance? instance,
        Action released
    ) {
        PrismAnnouncer prism = new();
        try {
            TaskCompletionSource restored = new();
            var openWindows = 0;
            CommandLineRouter? router = null;
            void Follow(MainWindow opened) {
                openWindows++;
                session?.Attach(opened);
                router?.Add(opened);
                opened.WindowOpened += (_, another) => Follow(another);
                opened.Disposed += (_, _) => {
                    if (--openWindows == 0) {
                        // Exiting: what a copy hands over from now on would be lost, so the next copy
                        // started is the first, once the session is written.
                        router?.Close();
                        session?.Dispose();
                        instance?.Dispose();
                        released();
                        prism.Dispose();
                    }
                };
            }

            router = new CommandLineRouter(
                () => {
                    MainWindow window = new(folders, settings, prism);
                    Follow(window);
                    window.ShowWithEditorFocused();
                    return window;
                },
                restored.Task
            );
            if (instance is not null) {
                // Messages that came while the app was starting wait for this; they're routed after
                // the restore, as the command line of this copy is.
                instance.MessageReceived += (_, e) => _ = router.RouteAsync(e.Message);
            }

            OpenMainWindows(folders, settings, session, prism, Follow, restored);
            if (commandLine is not null) {
                _ = router.RouteAsync(commandLine);
            }
        } catch {
            prism.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens the main windows the session kept, each shown once its current tab is back, or else one
    /// new window, each given to <paramref name="follow"/>; sets <paramref name="restored"/> once every
    /// window is back, every tab included. Must be called on the GUI thread.
    /// </summary>
    private static void OpenMainWindows(
        AppFolders folders,
        SettingsService settings,
        SessionService? session,
        PrismAnnouncer prism,
        Action<MainWindow> follow,
        TaskCompletionSource restored
    ) {
        var state = session?.Load();
        if (state is not { Windows.Count: > 0 }) {
            MainWindow window = new(folders, settings, prism);
            follow(window);
            window.ShowWithEditorFocused();
            restored.SetResult();
            return;
        }

        List<(MainWindow Window, WindowState State)> restoring = [];
        foreach (var windowState in state.Windows) {
            MainWindow window = new(folders, settings, prism);
            follow(window);
            restoring.Add((window, windowState));
        }

        // Nothing is backed up until every window is back: the tabs not yet restored need their backups.
        session!.IsRestoring = true;
        Application.Post(async () => {
            try {
                foreach (var (window, windowState) in restoring) {
                    await RestoreAsync(window, windowState);
                }
            } finally {
                session.IsRestoring = false;
                restored.SetResult();
            }
        });
    }

    /// <summary>
    /// Restores <paramref name="window"/> as the session kept it, showing it with the focus in its
    /// editor once its current tab is back, while the other tabs come back behind it; shown even when
    /// restoring failed, which is logged.
    /// </summary>
    private static async Task RestoreAsync(MainWindow window, WindowState state) {
        var isShown = false;
        void Show() {
            if (!isShown && !window.IsDisposed) {
                isShown = true;
                window.ShowWithEditorFocused();
            }
        }

        try {
            await window.RestoreAsync(state, Show);
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            Log.Error(ex, "App startup: unable to restore a window of the session");
        } finally {
            Show();
        }
    }
}
