using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tools;

namespace Oire.Stilion.Tests.Tools;

/// <summary>
/// The list of tools (<c>src/Stilion/Tools/tools.json</c>), and what the scripts do with it (<c>scripts/Tools.psm1</c>),
/// with archives served on this computer: an archive that isn't the one listed is never extracted, and a tool moves to
/// a new release whole or not at all.
/// </summary>
public sealed class ToolScriptTests: IDisposable {
    private const string ArchiveName = "tool-2.0-x64.zip";

    /// <summary>The other platform's, as ripgrep has one.</summary>
    private const string LinuxArchiveName = "tool-2.0-x64.tar.gz";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private readonly UpdateServer server = new();
    private readonly string folder = Directory.CreateTempSubdirectory("stilion-tools-").FullName;
    private readonly byte[] archive = ServedTool.Zip(("tool-2.0/tool.exe", "a tool"));
    private readonly byte[] linuxArchive = ServedTool.TarGz(("tool-2.0/tool", "a Linux tool"));

    public ToolScriptTests() {
        server.Put("/" + ArchiveName, archive);
        server.Put("/" + LinuxArchiveName, linuxArchive);
    }

    public void Dispose() {
        server.Dispose();
        FolderDeleter.Delete(folder);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string ManifestPath => RepositoryFolder.Combine("src", "Stilion", "Tools", "tools.json");

    private string Destination => Path.Combine(folder, "extracted");

    private string ArchiveHash => HashOf(archive);

    private static string HashOf(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>A tool as the list has it, at version 1.0, its archives the server's.</summary>
    private string Tool(long size, string hash, long linuxSize = 1, string linuxHash = "old", string? heldBack = null) =>
        JsonSerializer.Serialize(new {
            id = "tool",
            name = "Tool",
            version = "1.0",
            heldBack,
            archives = new[] {
                new { platform = "win-x64", asset = @"^tool-.+-x64\.zip$", url = server.AddressOf("/" + ArchiveName), size, sha256 = hash },
                new {
                    platform = "linux-x64",
                    asset = @"^tool-.+-x64\.tar\.gz$",
                    url = server.AddressOf("/" + LinuxArchiveName),
                    size = linuxSize,
                    sha256 = linuxHash,
                },
            },
        });

    /// <summary>A release as GitHub tells of it, with these files, each with the digest GitHub gives.</summary>
    private string Release(string tag, params (string Name, string Digest)[] files) => JsonSerializer.Serialize(new {
        tag_name = tag,
        assets = files.Select(file => new {
            name = file.Name,
            browser_download_url = server.AddressOf("/" + file.Name),
            digest = file.Digest,
        }),
    });

    /// <summary>
    /// Runs PowerShell with the module, <paramref name="body"/> finding <paramref name="arguments"/> in <c>$given</c>.
    /// </summary>
    /// <returns>Whether nothing went wrong, and what it printed: the error's own words when something did.</returns>
    private async Task<(bool Worked, string Output)> RunAsync(string body, params string[] arguments) {
        var script = Path.Combine(folder, "run.ps1");
        // Arguments through files: JSON's quotes would not all survive a command line.
        for (var index = 0; index < arguments.Length; index++) {
            await File.WriteAllTextAsync(Path.Combine(folder, $"{index}.txt"), arguments[index], Token);
        }

        await File.WriteAllTextAsync(script, $$"""
            $ErrorActionPreference = "Stop"
            [Console]::OutputEncoding = [Text.Encoding]::UTF8
            try {
                Import-Module '{{RepositoryFolder.Combine("scripts", "Tools.psm1")}}'
                & (Get-Module Tools) { $script:retryInterval = 1 }
                $given = @(foreach ($index in 0..9) {
                    $file = Join-Path $PSScriptRoot "$index.txt"
                    if (Test-Path $file) { Get-Content $file -Raw }
                })
                {{body}}
            } catch {
                "$_"
                exit 1
            }
            """, Token);
        ProcessStartInfo start = new("pwsh") {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script]) {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        try {
            var output = await process.StandardOutput.ReadToEndAsync(Token).WaitAsync(Limit, Token);
            await process.WaitForExitAsync(Token).WaitAsync(Limit, Token);
            return (process.ExitCode == 0, output.Trim().ReplaceLineEndings("\n"));
        } catch {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private Task<(bool Worked, string Output)> InstallAsync(string tool, string platform = "win-x64") => RunAsync(
        "Install-ToolArchive ($given[0] | ConvertFrom-Json) $given[2] $given[1]",
        tool,
        Destination,
        platform
    );

    /// <summary>Moves the tool to a release, then prints whether it moved and the tool as it is, a line for each archive.</summary>
    private Task<(bool Worked, string Output)> UpdateAsync(string release, string? heldBack = null) => RunAsync(
        """
        $tool = $given[0] | ConvertFrom-Json
        try { Update-Tool $tool ($given[1] | ConvertFrom-Json) } catch { "$_" }
        foreach ($archive in $tool.archives) { "$($tool.version) $($archive.size) $($archive.sha256)" }
        """,
        Tool(1, "old", heldBack: heldBack),
        release
    );

    [Fact]
    public void EveryToolIsPinnedByItsSizeAndHash() {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath));
        var tools = manifest.RootElement.GetProperty("tools").EnumerateArray().ToList();

        tools.Select(tool => tool.GetProperty("id").GetString()).Should().Contain(["ripgrep", "gettext"])
            .And.OnlyHaveUniqueItems();
        foreach (var archive in tools.SelectMany(tool => tool.GetProperty("archives").EnumerateArray())) {
            archive.GetProperty("url").GetString().Should().StartWith("https://");
            archive.GetProperty("size").GetInt64().Should().BePositive();
            archive.GetProperty("sha256").GetString().Should().MatchRegex("^[0-9a-f]{64}$");
        }
    }

    // The installer ships it with these notices: a pull request that moves it fails until they're brought up to it.
    [Fact]
    public void TheNoticesNameThePinnedRipgrep() {
        var ripgrep = ToolManifest.Embedded.GetTool("ripgrep");
        var archive = ripgrep.Archives.Single(static archive => archive.Platform == "win-x64");

        var notices = File.ReadAllText(RepositoryFolder.Combine("THIRD-PARTY-NOTICES.md"));

        notices.Should().Contain($"with ripgrep {ripgrep.Version},", "its version, license and libraries are listed there");
        notices.Should().Contain($"`{Path.GetFileName(archive.Url.AbsolutePath)}`");
        notices.Should().Contain($"ripgrep's repository at tag `{ripgrep.Version}`");
    }

    // So a pull request that moves a tool changes that tool's lines alone.
    [Fact]
    public async Task TheListIsWrittenBackAsItIs() {
        var copy = Path.Combine(folder, "tools.json");

        (await RunAsync("Set-ToolManifest (Get-ToolManifest) $given[0]", copy)).Should().Be((true, String.Empty));

        (await File.ReadAllTextAsync(copy, Token)).Should().Be(await File.ReadAllTextAsync(ManifestPath, Token));
    }

    [Fact]
    public async Task TheListedArchiveIsExtracted() {
        (await InstallAsync(Tool(archive.Length, ArchiveHash))).Should().Be((true, String.Empty));

        (await File.ReadAllTextAsync(Path.Combine(Destination, "tool-2.0", "tool.exe"), Token)).Should().Be("a tool");
    }

    // Get-Ripgrep.ps1 needs it for Linux.
    [Fact]
    public async Task ACompressedTarArchiveIsExtractedToo() {
        var tool = Tool(1, "old", linuxArchive.Length, HashOf(linuxArchive));

        (await InstallAsync(tool, "linux-x64")).Should().Be((true, String.Empty));

        (await File.ReadAllTextAsync(Path.Combine(Destination, "tool-2.0", "tool"), Token)).Should().Be("a Linux tool");
    }

    [Theory]
    [InlineData(0, "0000", "SHA-256")]
    [InlineData(1, null, "bytes")]
    public async Task AnotherArchiveIsNeverExtracted(int extraSize, string? hash, string reason) {
        var (worked, output) = await InstallAsync(Tool(archive.Length + extraSize, hash ?? ArchiveHash));

        worked.Should().BeFalse();
        output.Should().Contain(reason);
        Directory.Exists(Destination).Should().BeFalse();
    }

    [Fact]
    public async Task AToolMovesToANewRelease() {
        var (_, output) = await UpdateAsync(Release(
            "v2.0",
            ("tool-2.0-arm64.zip", String.Empty),
            (ArchiveName, $"sha256:{ArchiveHash}"),
            (LinuxArchiveName, $"sha256:{HashOf(linuxArchive)}")
        ));

        output.Should().Be($"True\n2.0 {archive.Length} {ArchiveHash}\n2.0 {linuxArchive.Length} {HashOf(linuxArchive)}");
    }

    [Fact]
    public async Task AToolAtItsLatestReleaseDownloadsNothing() {
        (await UpdateAsync(Release("v1.0", ("tool-1.0-x64.zip", String.Empty)))).Output.Should().Be("False\n1.0 1 old\n1.0 1 old");

        server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task AToolHeldBackStaysAndDownloadsNothing() {
        var release = Release("v2.0", (ArchiveName, String.Empty), (LinuxArchiveName, String.Empty));

        (await UpdateAsync(release, heldBack: "2.0 finds nothing")).Output.Should().Be("False\n1.0 1 old\n1.0 1 old");

        server.Requests.Should().BeEmpty();
    }

    // The first archive is there each time but once, and must not move without the second.
    [Theory]
    [InlineData("tool-2.0-arm64.zip", LinuxArchiveName, "", "0 files")]
    [InlineData(ArchiveName, "tool-2.0-arm64.tar.gz", "", "0 files")]
    [InlineData(ArchiveName, LinuxArchiveName, "sha256:0000", "GitHub says")]
    [InlineData(ArchiveName, "tool-2.1-x64.tar.gz", "", "couldn't be downloaded")]
    public async Task AToolStaysWholeWhenItCannotMove(string name, string linuxName, string linuxDigest, string reason) {
        var (_, output) = await UpdateAsync(Release("v2.0", (name, String.Empty), (linuxName, linuxDigest)));

        output.Should().Contain(reason).And.EndWith("\n1.0 1 old\n1.0 1 old");
    }
}
