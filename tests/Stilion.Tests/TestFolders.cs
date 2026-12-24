using System.Diagnostics;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests;

/// <summary>
/// The app's folders for a test run that gives none of its own: under the temporary folder, in a
/// folder of this run's alone, deleted as the run ends. Never the check runs' folders
/// (<see cref="AppFolders.ForCheckRun"/>), which a copy of Stilion run apart (<c>--instance</c>)
/// reads its settings from, so what a test saves there never reaches it.
/// </summary>
internal static class TestFolders {
    /// <summary>How long <see cref="Delete"/> waits for a file to be let go.</summary>
    private static readonly TimeSpan DeletionLimit = TimeSpan.FromSeconds(5);

    private static readonly Lazy<string> Root = new(() => {
        var root = Path.Combine(Path.GetTempPath(), "Stilion.Tests", "run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => {
            try {
                Directory.Delete(root, recursive: true);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                // A file still open: the temporary folder's own cleanup takes it.
            }
        };
        return root;
    });

    /// <summary>The folders of this run: settings, session, logs and imports, never the user's.</summary>
    public static AppFolders ForRun() => new(Root.Value, Root.Value);

    /// <summary>
    /// Deletes a test's own <paramref name="folder"/>, if it's there. Another program, such as an antivirus one, may hold a
    /// file just written for a moment, so it's tried again for up to 5 seconds; a file held longer fails the test.
    /// </summary>
    public static void Delete(string folder) {
        var elapsed = Stopwatch.StartNew();
        while (Directory.Exists(folder)) {
            try {
                Directory.Delete(folder, recursive: true);
                return;
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException && elapsed.Elapsed < DeletionLimit) {
                Thread.Sleep(50);
            }
        }
    }
}
