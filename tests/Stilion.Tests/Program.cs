using Oire.Stilion.Interop;
using WxKit;
using Xunit.MicrosoftTestingPlatform;
using Xunit.Runner.InProc.SystemConsole;

namespace Oire.Stilion.Tests;

/// <summary>
/// The test program's entry point, adapted from WxKit's own test project
/// (https://github.com/trypsynth/wxkit, <c>tests/WxKit.Tests/Program.cs</c>).
/// </summary>
/// <remarks>
/// Many tests touch the GUI, and every WxKit member has to be called on the GUI thread. So
/// wxWidgets gets the main thread, the xunit runner gets a thread of its own, and each GUI test
/// hands its body to the GUI thread through <see cref="Gui.Run(Action)"/>. The runner is chosen the
/// same way xunit's generated entry point chooses it. Tests do not run in parallel, as
/// <c>xunit.runner.json</c> says, because they share the one GUI thread.
/// </remarks>
internal static class Program {
    [STAThread]
    public static int Main(string[] args) {
        var result = 1;
        // As the app does: the UI Automation client of the tests holds editors' text to the end of the run.
        RichEditLibrary.KeepLoaded();
        var exitCode = Application.Run(() => {
            Gui.Start();
            Thread runner = new(() => {
                try {
                    result = RunTests(args);
                } finally {
                    Gui.Stop();
                }
            }) {
                Name = "xunit runner",
            };
            runner.Start();
        });

        return result != 0 ? result : exitCode;
    }

    private static int RunTests(string[] args) {
        if (args.Any(static arg => arg is "--server" or "--internal-msbuild-node")) {
            return TestPlatformTestFramework
                .RunAsync(args, SelfRegisteredExtensions.AddSelfRegisteredExtensions)
                .GetAwaiter()
                .GetResult();
        }

        return ConsoleRunner.Run(args).GetAwaiter().GetResult();
    }
}
