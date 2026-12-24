using System.Diagnostics;
using System.Formats.Tar;
using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tools;

namespace Oire.Stilion.Tests.Tools;

/// <summary>
/// Downloading a tool from a server on this computer: only the archive that was listed is ever extracted, inside its own
/// folder, the tool is there whole or not at all, and two copies of Stilion don't harm each other's.
/// </summary>
public sealed class ToolDownloaderTests: IDisposable {
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly ServedTool tool = new();
    private readonly CollectingProgress progress = new();

    public void Dispose() => tool.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task Download(ToolDownloader downloader) =>
        downloader.DownloadAsync(ServedTool.Id, progress, Token).WaitAsync(Limit, Token);

    /// <summary>The download fails for <paramref name="error"/> and leaves nothing behind.</summary>
    private async Task ShouldFail(ToolDownloader downloader, ToolDownloadError error) {
        (await FluentActions.Awaiting(() => Download(downloader)).Should().ThrowAsync<ToolDownloadException>())
            .Which.Error.Should().Be(error);
        tool.Left.Should().BeEmpty();
        tool.Log.Events.Should().Contain(entry => entry.Exception != null, "the log says why");
    }

    /// <summary>Puts a tool with a program in the folder of <paramref name="version"/>, and gives the program's path.</summary>
    private string Put(string version, string content = "old") {
        var path = Path.Combine(tool.Versions, version, "rg.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Theory]
    [InlineData("/tool.zip")]
    [InlineData("/tool.tar.gz")]
    public async Task TheToolIsInItsFolderWithoutTheArchivesOwn(string path) {
        var downloader = tool.Serve(path.EndsWith(".zip") ? ServedTool.Zip() : ServedTool.TarGz(), path);

        await Download(downloader);

        tool.Left.Should().Equal(ServedTool.Version);
        downloader.GetFolder(ServedTool.Id).Should().Be(tool.Target);
        (await File.ReadAllTextAsync(tool.Executable, Token)).Should().Be(ServedTool.Program);
        File.Exists(Path.Combine(tool.Target, "doc", "guide.md")).Should().BeTrue();
        progress.Percents[^1].Should().Be(100);
        new RipgrepLocator(tool.Target, tool.Folders.Local, static _ => null).Locate().Path.Should().Be(tool.Executable);
    }

    [Fact]
    public async Task AnArchiveWithNoFolderOfItsOwnIsTakenAsItIs() {
        await Download(tool.Serve(ServedTool.Zip(("rg.exe", "a"), ("readme.md", "b"))));

        Directory.GetFiles(tool.Target).Select(Path.GetFileName).Should().BeEquivalentTo("rg.exe", "readme.md");
    }

    [Fact]
    public async Task TheRequestSaysNothingOfTheUserOrTheComputer() {
        await Download(tool.Serve(ServedTool.Zip()));

        tool.Server.Requests.Should().Equal($"GET /tool.zip HTTP/1.1\r\nHost: {tool.Server.Authority}\r\n\r\n");
    }

    [Fact]
    public async Task AnotherFileThanTheOneListedLeavesNothingBehind() =>
        await ShouldFail(tool.Serve(ServedTool.Zip(), sha256: new string('0', 64)), ToolDownloadError.WrongFile);

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task AFileOfAnotherSizeLeavesNothingBehind(int difference) {
        var archive = ServedTool.Zip();

        await ShouldFail(tool.Serve(archive, size: archive.Length + difference), ToolDownloadError.WrongFile);
    }

    [Fact]
    public async Task AFileThatIsNoArchiveLeavesNothingBehind() =>
        await ShouldFail(tool.Serve("not a zip"u8.ToArray()), ToolDownloadError.WrongFile);

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("tool/../../outside.txt")]
    [InlineData(@"..\outside.txt")]
    public async Task AnEntryThatLeadsOutOfTheFolderIsRefused(string name) {
        foreach (var (archive, path) in new[] {
            (ServedTool.Zip(("tool/rg.exe", "a"), (name, "b")), "/tool.zip"),
            (ServedTool.TarGz(("tool/rg.exe", "a"), (name, "b")), "/tool.tar.gz"),
        }) {
            await ShouldFail(tool.Serve(archive, path), ToolDownloadError.Other);
        }

        Directory.GetFiles(tool.Folders.Local, "*outside*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    // Refused or written inside, as .NET chooses.
    [Theory]
    [InlineData("/tool.zip")]
    [InlineData("/tool.tar.gz")]
    public async Task AnEntryWithAnAbsoluteNameIsNeverWrittenThere(string path) {
        var outside = Path.Combine(tool.Folders.Local, "outside.txt");
        (string, string)[] files = [("tool/rg.exe", "a"), (outside.Replace('\\', '/'), "b"), (outside[2..], "c")];

        try {
            await Download(tool.Serve(path.EndsWith(".zip") ? ServedTool.Zip(files) : ServedTool.TarGz(files), path));
        } catch (ToolDownloadException) {
            tool.Left.Should().BeEmpty();
        }

        File.Exists(outside).Should().BeFalse();
    }

    // What came after it would be written through the link.
    [Fact]
    public async Task ALinkThatLeadsOutOfTheFolderIsRefused() => await ShouldFail(
        tool.Serve(ServedTool.TarGz([new PaxTarEntry(TarEntryType.SymbolicLink, "tool/link") { LinkName = "../../.." }]), "/tool.tar.gz"),
        ToolDownloadError.Other
    );

    [Fact]
    public async Task AnAddressThatIsntAllowedIsNeverAsked() {
        // Null: as in the app, which reads from HTTPS alone.
        using ToolDownloader downloader = new(tool.Folders, new ToolManifest {
            Tools = [
                new Tool {
                    Id = ServedTool.Id,
                    Version = ServedTool.Version,
                    Archives = [new ToolArchive { Platform = "win-x64", Url = tool.Server.AddressOf("/tool.zip"), Size = 1, Sha256 = "" }],
                },
            ],
        });

        (await FluentActions.Awaiting(() => Download(downloader)).Should().ThrowAsync<ToolDownloadException>())
            .Which.Error.Should().Be(ToolDownloadError.WrongFile);

        tool.Server.Requests.Should().BeEmpty();
        tool.Left.Should().BeEmpty();
    }

    [Fact]
    public async Task AServerThatRefusesIsntTakenForALostConnection() =>
        await ShouldFail(tool.CreateDownloader("/nothing-here.zip", new string('0', 64), 10), ToolDownloadError.Other);

    [Fact]
    public async Task AServerThatCantBeReachedIsAFailedConnection() {
        string address;
        using (UpdateServer gone = new()) {
            address = gone.AddressOf("/tool.zip").AbsoluteUri;
        }

        await ShouldFail(tool.CreateDownloader(address, new string('0', 64), 10, static _ => true), ToolDownloadError.Connection);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AServerThatGoesSilentOrBreaksOffIsAFailedConnection(bool isSilent) {
        if (isSilent) {
            tool.Server.Stall("/tool.zip", 1000, new byte[500]);
        } else {
            // The answer ends before the size it says.
            tool.Server.PutCut("/tool.zip", 1000, new byte[500]);
        }

        await ShouldFail(
            tool.CreateDownloader("/tool.zip", new string('0', 64), 1000, silenceLimit: TimeSpan.FromMilliseconds(500)),
            ToolDownloadError.Connection
        );
    }

    [Fact]
    public async Task CanceledItLeavesNothingBehind() {
        tool.Server.Stall("/tool.zip", 1000, new byte[500]);
        var downloader = tool.CreateDownloader("/tool.zip", new string('0', 64), 1000);
        using CancellationTokenSource stopping = new();

        var downloading = downloader.DownloadAsync(ServedTool.Id, progress, stopping.Token);
        await Wait(() => progress.Percents.Count > 0);
        tool.Left.Should().ContainSingle().Which.Should().StartWith(ToolDownloader.TemporaryPrefix);
        await stopping.CancelAsync();

        await FluentActions.Awaiting(() => downloading.WaitAsync(Limit, Token)).Should().ThrowAsync<OperationCanceledException>();
        tool.Left.Should().BeEmpty();
    }

    [Fact]
    public async Task OtherVersionsGoOnceItsThere() {
        Put("15.1.0");
        Put("14.0.0");

        await Download(tool.Serve(ServedTool.Zip()));

        tool.Left.Should().Equal(ServedTool.Version);
    }

    [Fact]
    public async Task AFailedDownloadLeavesTheOtherVersionsThere() {
        var old = Put("15.1.0");

        await FluentActions.Awaiting(() => Download(tool.Serve(ServedTool.Zip(), sha256: new string('0', 64))))
            .Should().ThrowAsync<ToolDownloadException>();

        tool.Left.Should().Equal("15.1.0");
        File.Exists(old).Should().BeTrue();
    }

    // An older Stilion searches with it, or a program holds one of its files.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherVersionInUseStaysAndStopsNothing(bool isRunning) {
        var old = Put("15.1.0");
        if (isRunning) {
            File.Copy(TestRipgrep.Path, old, overwrite: true);
        }

        // With nothing on its standard input, it waits.
        using var running = isRunning
            ? Process.Start(new ProcessStartInfo(old, ["x", "-"]) { RedirectStandardInput = true, CreateNoWindow = true })
            : null;
        try {
            using var held = isRunning ? null : File.OpenRead(old);

            await Download(tool.Serve(ServedTool.Zip()));

            File.Exists(tool.Executable).Should().BeTrue();
            if (running is null) {
                File.Exists(old).Should().BeTrue();
                tool.Log.Events.Should().Contain(entry => entry.MessageTemplate.Text.Contains("in use"));
            } else {
                // Windows lets it be moved while it runs, but not deleted.
                running.HasExited.Should().BeFalse();
                tool.Left.Should().HaveCount(2).And.Contain(name => name.StartsWith(ToolDownloader.TemporaryPrefix));
                tool.Log.Events.Should().Contain(entry => entry.MessageTemplate.Text.Contains("Couldn't delete"));
            }
        } finally {
            running?.StandardInput.Close();
            running?.WaitForExit(Limit);
        }
    }

    [Fact]
    public async Task TwoDownloadsAtOnceBothEndWithTheToolThere() {
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Download(tool.Serve(ServedTool.Zip()))));

        tool.Left.Should().Equal(ServedTool.Version);
        (await File.ReadAllTextAsync(tool.Executable, Token)).Should().Be(ServedTool.Program);
    }

    // Another copy of Stilion is still downloading, or was cut short days ago.
    [Fact]
    public async Task ATemporaryFolderGoesOnlyOnceItsAbandoned() {
        var current = Directory.CreateDirectory(Path.Combine(tool.Versions, ToolDownloader.TemporaryPrefix + "current"));
        var abandoned = Directory.CreateDirectory(Path.Combine(tool.Versions, ToolDownloader.TemporaryPrefix + "abandoned"));
        abandoned.LastWriteTimeUtc = DateTime.UtcNow - ToolDownloader.AbandonedAfter - TimeSpan.FromMinutes(1);

        await Download(tool.Serve(ServedTool.Zip()));

        tool.Left.Should().BeEquivalentTo(current.Name, ServedTool.Version);
    }

    // As an antivirus leaves one it took the program from.
    [Fact]
    public async Task ADamagedToolIsReplaced() {
        await Download(tool.Serve(ServedTool.Zip()));
        File.Delete(tool.Executable);

        await Download(tool.Serve(ServedTool.Zip()));

        (await File.ReadAllTextAsync(tool.Executable, Token)).Should().Be(ServedTool.Program);
        tool.Left.Should().Equal(ServedTool.Version);
    }

    // Another program holds one of its files for longer than the tries last.
    [Fact]
    public async Task ADamagedToolInUseStaysAndTheDownloadFails() {
        var damaged = Put(ServedTool.Version);
        using var held = File.OpenRead(damaged);

        (await FluentActions.Awaiting(() => Download(tool.Serve(ServedTool.Zip()))).Should().ThrowAsync<ToolDownloadException>())
            .Which.Error.Should().Be(ToolDownloadError.Other);

        tool.Left.Should().Equal(ServedTool.Version);
        Directory.GetFiles(tool.Target).Should().Equal(damaged);
    }

    [Fact]
    public async Task AFolderTheUserMayNotWriteToIsAFailureOfTheDisk() {
        var folder = Directory.CreateDirectory(tool.Versions);
        FileSystemAccessRule rule = new(
            new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.CreateDirectories | FileSystemRights.CreateFiles,
            AccessControlType.Deny
        );
        var security = folder.GetAccessControl();
        security.AddAccessRule(rule);
        folder.SetAccessControl(security);
        try {
            await ShouldFail(tool.Serve(ServedTool.Zip()), ToolDownloadError.Disk);
        } finally {
            security.RemoveAccessRule(rule);
            folder.SetAccessControl(security);
        }
    }

    // Another copy of Stilion was faster, and searches with it already: nothing there may change.
    [Fact]
    public async Task AWholeToolThereAlreadyIsLeftAlone() {
        await Download(tool.Serve(ServedTool.Zip()));
        using var held = File.OpenRead(tool.Executable);

        await Download(tool.Serve(ServedTool.Zip()));

        tool.Left.Should().Equal(ServedTool.Version);
    }

    // As tools.json has it, read here by other means.
    [Fact]
    public void TheEmbeddedListIsTheRepositorys() {
        using var file = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(RepositoryFolder.Combine("src", "Stilion", "Tools", "tools.json"))
        );
        var expected = file.RootElement.GetProperty("tools").EnumerateArray()
            .Single(static listed => listed.GetProperty("id").GetString() == ServedTool.Id);

        var ripgrep = ToolManifest.Embedded.GetTool(ServedTool.Id);

        ripgrep.Version.Should().Be(expected.GetProperty("version").GetString());
        var archive = expected.GetProperty("archives")[0];
        ripgrep.Archives.Should().HaveCount(expected.GetProperty("archives").GetArrayLength());
        ripgrep.Archives[0].Should().Be(new ToolArchive {
            Platform = archive.GetProperty("platform").GetString()!,
            Url = new Uri(archive.GetProperty("url").GetString()!),
            Size = archive.GetProperty("size").GetInt64(),
            Sha256 = archive.GetProperty("sha256").GetString()!,
        });
        FluentActions.Invoking(() => ToolManifest.Embedded.GetTool("nothing")).Should().Throw<ArgumentException>();
    }

    private static async Task Wait(Func<bool> condition) {
        var watch = Stopwatch.StartNew();
        while (!condition()) {
            watch.Elapsed.Should().BeLessThan(Limit);
            await Task.Delay(10, Token);
        }
    }
}
