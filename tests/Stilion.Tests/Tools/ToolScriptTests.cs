using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Tests.Services;

namespace Oire.Stilion.Tests.Tools;

/// <summary>
/// The list of tools (<c>src/Stilion/Tools/tools.json</c>), and what the scripts do with it (<c>scripts/Tools.psm1</c>),
/// with archives served on this computer: an archive that isn't the one listed is never extracted, and a tool moves to
/// a new release whole or not at all.
/// </summary>
public sealed class ToolScriptTests: IDisposable {
    private const string ArchivePath = "/tool-2.0-x64.zip";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private readonly UpdateServer server = new();
    private readonly string folder = Directory.CreateTempSubdirectory("stilion-tools-").FullName;
    private readonly byte[] archive = Zip();

    public void Dispose() {
        server.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string ManifestPath => RepositoryFolder.Combine("src", "Stilion", "Tools", "tools.json");

    private string Destination => Path.Combine(folder, "extracted");

    private string ArchiveHash => Convert.ToHexStringLower(SHA256.HashData(archive));

    private static byte[] Zip() {
        using MemoryStream content = new();
        using (ZipArchive zip = new(content, ZipArchiveMode.Create)) {
            using var file = zip.CreateEntry("tool-2.0/tool.exe").Open();
            file.Write("a tool"u8);
        }

        return content.ToArray();
    }

    /// <summary>A tool as the list has it, at version 1.0, its archive the server's.</summary>
    private string Tool(long size, string hash) => JsonSerializer.Serialize(new {
        id = "tool",
        name = "Tool",
        version = "1.0",
        archives = new[] {
            new { platform = "win-x64", asset = @"^tool-.+-x64\.zip$", url = server.AddressOf(ArchivePath), size, sha256 = hash },
        },
    });

    /// <summary>A release as GitHub tells of it.</summary>
    private string Release(string tag, string digest, params string[] names) => JsonSerializer.Serialize(new {
        tag_name = tag,
        assets = names.Select(name => new { name, browser_download_url = server.AddressOf(ArchivePath), digest }),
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

    private Task<(bool Worked, string Output)> InstallAsync(string tool) => RunAsync(
        "Install-ToolArchive ($given[0] | ConvertFrom-Json) win-x64 $given[1]",
        tool,
        Destination
    );

    /// <summary>Moves the tool to a release, then prints whether it moved and the tool as it is.</summary>
    private Task<(bool Worked, string Output)> UpdateAsync(string release) => RunAsync(
        """
        $tool = $given[0] | ConvertFrom-Json
        try { Update-Tool $tool ($given[1] | ConvertFrom-Json) } catch { "$_" }
        $archive = $tool.archives[0]
        "$($tool.version) $($archive.size) $($archive.sha256)"
        """,
        Tool(1, "old"),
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

    // So a pull request that moves a tool changes that tool's lines alone.
    [Fact]
    public async Task TheListIsWrittenBackAsItIs() {
        var copy = Path.Combine(folder, "tools.json");

        (await RunAsync("Set-ToolManifest (Get-ToolManifest) $given[0]", copy)).Should().Be((true, String.Empty));

        (await File.ReadAllTextAsync(copy, Token)).Should().Be(await File.ReadAllTextAsync(ManifestPath, Token));
    }

    [Fact]
    public async Task TheListedArchiveIsExtracted() {
        server.Put(ArchivePath, archive);

        (await InstallAsync(Tool(archive.Length, ArchiveHash))).Should().Be((true, String.Empty));

        (await File.ReadAllTextAsync(Path.Combine(Destination, "tool-2.0", "tool.exe"), Token)).Should().Be("a tool");
    }

    [Theory]
    [InlineData(0, "0000", "SHA-256")]
    [InlineData(1, null, "bytes")]
    public async Task AnotherArchiveIsNeverExtracted(int extraSize, string? hash, string reason) {
        server.Put(ArchivePath, archive);

        var (worked, output) = await InstallAsync(Tool(archive.Length + extraSize, hash ?? ArchiveHash));

        worked.Should().BeFalse();
        output.Should().Contain(reason);
        Directory.Exists(Destination).Should().BeFalse();
    }

    [Fact]
    public async Task AToolMovesToANewRelease() {
        server.Put(ArchivePath, archive);

        var (_, output) = await UpdateAsync(Release("v2.0", $"sha256:{ArchiveHash}", "tool-2.0-arm64.zip", "tool-2.0-x64.zip"));

        output.Should().Be($"True\n2.0 {archive.Length} {ArchiveHash}");
    }

    [Fact]
    public async Task AToolAtItsLatestReleaseDownloadsNothing() {
        (await UpdateAsync(Release("v1.0", String.Empty, "tool-1.0-x64.zip"))).Output.Should().Be("False\n1.0 1 old");

        server.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("tool-2.0-arm64.zip", "0 files")]
    [InlineData("tool-2.0-x64.zip", "GitHub says")]
    public async Task AToolStaysWholeWhenItCannotMove(string name, string reason) {
        server.Put(ArchivePath, archive);

        var (_, output) = await UpdateAsync(Release("v2.0", "sha256:0000", name));

        output.Should().Contain(reason).And.EndWith("\n1.0 1 old");
    }
}
