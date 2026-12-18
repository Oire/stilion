using System.Diagnostics;
using Oire.Punctum.Measuring;
using Oire.Punctum.Services;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils;
using Serilog;
using WxKit;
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
    /// <c>%TEMP%\Oire\Punctum\logs</c> rather than the user's logs folder.
    /// </param>
    [STAThread]
    private static int Main(string[] args) {
        var options = StartupOptions.Parse(args);

        // Logging first, so everything after it can be logged. A check run logs to the temporary
        // folder, never to the user's logs.
        var folders = options.IsCheckRun ? AppFolders.ForCheckRun() : AppFolders.ForUser();
        try {
            LoggingService.Start(folders);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // The app runs on without a log rather than not at all.
            Debug.WriteLine($"App startup: unable to start logging: {ex}");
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
                OpenMainWindow(folders, settings);
            });

            var exitCode = options.GetExitCode(loopResult, runResult);
            Log.Information("App shutdown: exit code {ExitCode}", exitCode);

            return exitCode;
        } catch (Exception ex) {
            Log.Fatal(ex, "App startup: unable to initialize the application");

            return ExitCode.Error;
        } finally {
            LoggingService.Stop();
        }
    }

    /// <summary>
    /// Opens the main window with the focus in its editor, announcing through the app's one
    /// <see cref="PrismAnnouncer"/>, which every window File, New Window opens shares, and which goes
    /// with the last of them. Must be called on the GUI thread.
    /// </summary>
    private static void OpenMainWindow(AppFolders folders, SettingsService settings) {
        PrismAnnouncer prism = new();
        try {
            MainWindow window = new(folders, settings, prism);
            var openWindows = 0;
            void Follow(MainWindow opened) {
                openWindows++;
                opened.WindowOpened += (_, another) => Follow(another);
                opened.Disposed += (_, _) => {
                    if (--openWindows == 0) {
                        prism.Dispose();
                    }
                };
            }

            Follow(window);
            window.ShowWithEditorFocused();
        } catch {
            prism.Dispose();
            throw;
        }
    }
}
