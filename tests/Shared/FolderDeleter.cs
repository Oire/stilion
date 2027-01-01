using System.Diagnostics;
using System.Globalization;

namespace Oire.Stilion.Tests.Shared;

/// <summary>Deletes the tests' temporary folders, in the app's tests and the Engine's: every one of them goes through here.</summary>
/// <remarks>
/// On Windows a file may be held for a moment after the test is done with it: by an antivirus program or the search indexer,
/// by a program the test ran that is on its way out, or by Stilion itself, whose read of a file goes on to the end of its
/// block once the window that asked for it is gone. So it's tried again for a few seconds, and what is held longer, which
/// may be a file never closed, fails the test, with its name and who holds it.
/// </remarks>
internal static class FolderDeleter {
    /// <summary>How long a folder is tried for.</summary>
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(5);

    /// <summary>The most files named as held: asking Windows about each takes a while.</summary>
    private const int MaximumNamed = 20;

    /// <summary>Everything in a folder, at any depth, but for what is behind a link.</summary>
    private static readonly EnumerationOptions Everything = new() {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <summary>
    /// Deletes <paramref name="folder"/> with all it holds, read-only files included, if it's there, trying again for up to
    /// 5 seconds.
    /// </summary>
    /// <exception cref="IOException">It's there still; the message says what is held, and by whom.</exception>
    public static void Delete(string folder) => Delete(folder, DefaultLimit);

    /// <summary>As <see cref="Delete(String)"/>, trying for up to <paramref name="limit"/>.</summary>
    internal static void Delete(string folder, TimeSpan limit) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        var clock = Stopwatch.StartNew();
        while (Directory.Exists(folder)) {
            try {
                Directory.Delete(folder, recursive: true);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                if (clock.Elapsed >= limit) {
                    throw new IOException(Describe(folder, limit), error);
                }

                AllowDeleting(folder);
                Thread.Sleep(50);
            }
        }
    }

    /// <summary>Takes the read-only attribute, which Windows doesn't delete a file with, off every file.</summary>
    private static void AllowDeleting(string folder) {
        if (!OperatingSystem.IsWindows()) {
            return;
        }

        try {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", Everything).Where(file => file.IsReadOnly)) {
                file.IsReadOnly = false;
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            // Going, or held: the next try says so.
        }
    }

    /// <summary>What keeps <paramref name="folder"/> there.</summary>
    private static string Describe(string folder, TimeSpan limit) {
        List<string> lines = [
            String.Create(CultureInfo.InvariantCulture, $"{folder} couldn't be deleted in {limit.TotalSeconds} seconds."),
        ];
        try {
            var files = Directory.EnumerateFiles(folder, "*", Everything).Take(MaximumNamed).ToList();
            lines.AddRange(files.Select(file => $"{Path.GetRelativePath(folder, file)}: {DescribeHolders(file)}"));
            if (files.Count == 0) {
                lines.Add("No file is left in it: a program may be in one of its folders, or watch one.");
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            lines.Add($"What is left in it can't be listed: {error.Message}");
        }

        return String.Join("\n", lines);
    }

    private static string DescribeHolders(string file) {
        var holders = OperatingSystem.IsWindows() ? FileHolders.Find(file) : [];
        return holders.Count == 0
            ? "still there, and no program is known to hold it."
            : $"held by {String.Join(", ", holders.Select(DescribeProcess))}.";
    }

    private static string DescribeProcess(int id) {
        if (id == Environment.ProcessId) {
            return $"this test run itself (process {id})";
        }

        try {
            using var process = Process.GetProcessById(id);
            return $"{process.ProcessName} (process {id})";
        } catch (Exception error) when (error is ArgumentException or InvalidOperationException) {
            return $"process {id}, which has ended";
        }
    }
}
