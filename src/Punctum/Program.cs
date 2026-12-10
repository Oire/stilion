using System.Diagnostics;
using Oire.Punctum.Ui;
using WxKit;
using CommandLine = Oire.Punctum.Utils.Constants.CommandLine;
using ExitCode = Oire.Punctum.Utils.Constants.ExitCode;

namespace Oire.Punctum;

internal static class Program {
    /// <summary>
    /// The main entry point for the application.
    /// </summary>
    /// <param name="args">
    /// The command line: <c>--smoke</c> runs the smoke check (see <see cref="Smoke"/>) and exits
    /// with its result, writing a failure to <c>%TEMP%\punctum-smoke.txt</c>.
    /// </param>
    [STAThread]
    private static int Main(string[] args) {
        // Exceptions on a background thread or in a dropped Task do not reach the try/catch
        // below; without these two handlers they vanish with no trace. Logging comes in Phase 1;
        // until then they go to Debug.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            if (e.ExceptionObject is Exception ex) {
                Debug.WriteLine($"Unhandled exception on a background thread: {ex}");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) => {
            Debug.WriteLine($"Unobserved task exception: {e.Exception}");
            e.SetObserved();
        };

        // An exception thrown by an event handler on the GUI thread is reported and the event loop
        // goes on, rather than taking the app down.
        Application.UnhandledException += (_, e) => {
            Debug.WriteLine($"Unhandled exception on the GUI thread: {e.Exception}");
            e.Handled = true;
        };

        if (args.Contains(CommandLine.Smoke, StringComparer.Ordinal)) {
            return Smoke.Run(
                Smoke.BuiltInExpectations,
                Path.Combine(Path.GetTempPath(), CommandLine.SmokeFailureFileName)
            );
        }

        try {
            return Application.Run(() => {
                var window = new SpikeWindow();
                window.Show();
            });
        } catch (Exception ex) {
            Debug.WriteLine($"App startup: unable to initialize the application: {ex}");

            return ExitCode.Error;
        }
    }
}
