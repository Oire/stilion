using System.Diagnostics;
using AwesomeAssertions;

namespace Oire.Stilion.Engine.Tests.Shared;

/// <summary>
/// What every test's temporary folder goes with: it deletes whatever is there, waits for a file held for a moment, and says
/// what was held, and by whom, when it gives up.
/// </summary>
public sealed class FolderDeleterTests: IDisposable {
    private const string WindowsOnly = "Only Windows keeps a file that is open from being deleted.";

    private static readonly TimeSpan Briefly = TimeSpan.FromMilliseconds(200);

    private readonly string folder = Directory.CreateTempSubdirectory("stilion-deleter-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => FolderDeleter.Delete(folder);

    private string Write(string name) {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "text");
        return path;
    }

    private static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    [Fact]
    public void DeletesAllTheFolderHoldsReadOnlyFilesIncluded() {
        Write("a.txt");
        File.SetAttributes(Write(Path.Combine("deep", "down", "b.txt")), FileAttributes.ReadOnly);

        FolderDeleter.Delete(folder);

        Directory.Exists(folder).Should().BeFalse();
    }

    [Fact]
    public void AFolderThatIsntThereIsFine() {
        var gone = Path.Combine(folder, "gone");

        FolderDeleter.Delete(gone);

        Directory.Exists(gone).Should().BeFalse();
    }

    [Fact]
    public void WhatIsBehindALinkStaysAsItWas() {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Making a link needs a right on Windows.");
        var kept = Write(Path.Combine("kept", "a.txt"));
        var project = Path.Combine(folder, "project");
        Directory.CreateDirectory(project);
        Directory.CreateSymbolicLink(Path.Combine(project, "link"), Path.Combine(folder, "kept"));

        FolderDeleter.Delete(project);

        Directory.Exists(project).Should().BeFalse();
        File.Exists(kept).Should().BeTrue();
    }

    [Fact]
    public async Task WaitsForAFileHeldForAMoment() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var holder = Hold(Write("held.txt"));
        var deleting = Task.Run(() => FolderDeleter.Delete(folder), Token);

        await Task.Delay(Briefly, Token);
        deleting.IsCompleted.Should().BeFalse();
        await holder.DisposeAsync();

        await deleting;
        Directory.Exists(folder).Should().BeFalse();
    }

    [Fact]
    public void GivingUpItNamesTheFileThisRunNeverClosed() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        using var holder = Hold(Write(Path.Combine("deep", "held.txt")));
        Write("free.txt");

        var delete = () => FolderDeleter.Delete(folder, Briefly);

        delete.Should().Throw<IOException>().WithInnerException<IOException>();
        delete.Should().Throw<IOException>().WithMessage(
            $"{folder} couldn't be deleted in 0.2 seconds.\n"
                + $"{Path.Combine("deep", "held.txt")}: held by this test run itself (process {Environment.ProcessId})."
        );
    }

    [Fact]
    public async Task GivingUpItNamesTheOtherProgramThatHoldsAFile() {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var path = Path.Combine(folder, "held.txt");
        // Waits for a line, with the file open.
        ProcessStartInfo start = new("cmd.exe", "/d /c set /p line= > held.txt") {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
        };
        using var holder = Process.Start(start)!;
        try {
            while (!File.Exists(path)) {
                holder.HasExited.Should().BeFalse();
                await Task.Delay(10, Token);
            }

            var delete = () => FolderDeleter.Delete(folder, Briefly);

            delete.Should().Throw<IOException>().WithMessage($"*\nheld.txt: held by cmd (process {holder.Id}).");
        } finally {
            holder.StandardInput.Close();
            await holder.WaitForExitAsync(Token);
        }
    }
}
