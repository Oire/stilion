using System.Diagnostics;
using Oire.Stilion.Interop;
using Oire.Stilion.Measuring;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion;

internal static class Program {
    /// <summary>
    /// The main entry point for the application.
    /// </summary>
    /// <param name="args">
    /// The command line: <c>--smoke</c> runs the smoke check (see <see cref="Smoke"/>) inside the
    /// event loop and exits with its result, writing a failure to <c>%TEMP%\stilion-smoke.txt</c>.
    /// <c>--measure-coloring --out &lt;file&gt;</c> measures coloring (see
    /// <see cref="ColoringMeasurer"/>), writes the measurements to the file and exits, writing a
    /// failure to <c>%TEMP%\stilion-measure-coloring.txt</c>. <c>--measure-search --out &lt;file&gt;</c>
    /// does the same for search (see <see cref="SearchMeasurer"/>), with no window, writing a failure to
    /// <c>%TEMP%\stilion-measure-search.txt</c>. All three log to
    /// <c>%TEMP%\Oire\Stilion\logs</c> rather than the user's logs folder. Any other argument is a
    /// folder or a file to open, <c>&lt;file&gt;[:line[:column]]</c> (<see cref="StartupOptions.ResolvePath"/>),
    /// in the copy already running if there's one (<see cref="CommandLineRouter"/>): this copy then
    /// hands it the command line and exits with <see cref="ExitCode.Success"/> at once.
    /// <c>--file-associations</c> opens Settings on its File Associations page, there too.
    /// <c>--version</c> prints the version and exits (<see cref="StandardStreams"/>).
    /// <c>--instance &lt;name&gt;</c> runs a Stilion apart from the one in use, its files in the
    /// temporary folder.
    /// </param>
    [STAThread]
    private static int Main(string[] args) {
        var options = StartupOptions.Parse(args);
        if (options.IsVersion) {
            return StandardStreams.TryWriteLine(AppVersion.Current) ? ExitCode.Success : ExitCode.Error;
        }

        // Nothing is printed from here on, and whoever reads the command's output is waiting for its end.
        StandardStreams.Release();

        // Before anything else, so a copy started while another runs hands over its command line, with
        // the current folder its paths resolve against, and exits at once: no log, no settings, no
        // window, no prism. A check run never claims.
        var commandLine = CommandLineRouter.CreateMessage(
            Environment.CurrentDirectory,
            options.Paths,
            options.IsForFileAssociations
        );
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

        // Logging first, so everything after it can be logged. A check run, and a Stilion apart from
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
                "App startup: version={Version} smoke={IsSmoke} measureColoring={IsMeasuringColoring} measureSearch={IsMeasuringSearch}",
                typeof(Program).Assembly.GetName().Version,
                options.IsSmoke,
                options.IsMeasuringColoring,
                options.IsMeasuringSearch
            );

            if (options.IsMeasuringSearch) {
                // Before the event loop, which it doesn't need and which ends when no window is left.
                return SearchMeasurer.RunAsync(
                    options.OutputPath,
                    Path.Combine(Path.GetTempPath(), CommandLine.MeasureSearchFailureFileName)
                ).GetAwaiter().GetResult();
            }

            RichEditLibrary.KeepLoaded();
            var loopResult = Application.Run(() => {
                if (options.IsSmoke) {
                    // Inside the event loop, as the window needs it, once the loop has started.
                    Application.Post(async () => {
                        try {
                            runResult = await Smoke.RunAsync(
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

                // Not for a check run: a dialog nobody closes makes it fail, which an error of wxWidgets' should.
                if (!WxErrorCollector.Start()) {
                    Log.Warning("App startup: wxWidgets shows its own errors, rather than Stilion logging them");
                }

                // Before any window, whose text is translated as it's made: a new language takes a new start.
                var language = InterfaceLanguages.Apply(settings.Current.General.InterfaceLanguage);
                // Menus, dialogs and the frame follow Windows' light or dark setting, as the editor's
                // theme does; Windows applications don't unless they ask.
                Application.SetAppearance(Appearance.System);
                // Only the copy that holds the instance keeps the session: it alone hears the copies
                // started after it, so no other writes over its backups.
                var session = instance is null ? null : CreateSession(folders);
                SharedServices shared = new(
                    folders,
                    settings,
                    options.IsSeparateInstance,
                    keepsSession: instance is not null,
                    // For the installed copy alone, which Windows knows by its shortcut.
                    () => ToastPresenter.Create(ToastShortcut.Find(), folders),
                    () => new UpdateService(folders, UpdateSource.Stilion, new InstallerStarter(), () => language),
                    new AssociationService(new WindowsAssociationRegistry(), InstalledCopy.Find())
                );
                StartWindows(
                    folders,
                    settings,
                    shared,
                    session,
                    options.Paths.Count > 0 || options.IsForFileAssociations ? commandLine : null,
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
            // Windows ends the process once every handler returned, past the end of Main.
            session.SessionEnded += (_, _) => LoggingService.Stop();
            return session;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Log.Error(ex, "App startup: unable to create the session folder; no session is kept");
            return null;
        }
    }

    /// <summary>
    /// Opens the main windows (<see cref="WindowStarter"/>): those the session kept, or else one new
    /// window; then what the command line asks for (<paramref name="commandLine"/>), and what each copy
    /// started later hands over through <paramref name="instance"/>. The windows announce through the
    /// app's one <see cref="PrismAnnouncer"/> and color through its one
    /// <see cref="Coloring.GrammarCatalog"/>, and list its one <see cref="NotificationCenter"/>'s
    /// notifications, which every window File, New Window or the command line
    /// opens shares; the announcer goes, with the session and the instance, with the last of them.
    /// Must be called on the GUI thread.
    /// </summary>
    /// <param name="folders">The app's folders.</param>
    /// <param name="settings">The settings, which every window shares.</param>
    /// <param name="shared">The notifications, the updates, the ripgrep and the file associations every window shares, disposed with the last window.</param>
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
        SharedServices shared,
        SessionService? session,
        IReadOnlyList<string>? commandLine,
        SingleInstance? instance,
        Action released
    ) {
        // One catalog of languages, so one a window imports or removes reaches every window.
        var grammars = MainWindow.CreateGrammars(folders);
        PrismAnnouncer prism = new();
        try {
            WindowStarter starter = new(
                () => new MainWindow(
                    folders,
                    settings,
                    prism,
                    shared.Associations,
                    grammars,
                    shared.Notifications,
                    shared.Updates,
                    shared.Ripgrep
                ),
                window => window.ShowWithEditorFocused(),
                session,
                () => {
                    instance?.Dispose();
                    released();
                    prism.Dispose();
                    shared.Dispose();
                },
                WxErrorCollector.WriteToLog
            );
            if (instance is not null) {
                // Messages that came while the app was starting wait for this; they're routed after
                // the restore, as the command line of this copy is.
                instance.MessageReceived += (_, e) => _ = starter.Router.RouteAsync(e.Arguments);
            }

            starter.Start(commandLine);
            _ = shared.StartAsync(starter.Restored);
        } catch {
            prism.Dispose();
            throw;
        }
    }
}
