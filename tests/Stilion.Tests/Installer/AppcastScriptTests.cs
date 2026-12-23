using System.Diagnostics;
using System.Xml.Linq;
using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Utils;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// What <c>Build-Installer.ps1</c> does for a release (<c>installer/Release.psm1</c> and <c>AppcastNotes.psm1</c>),
/// with keys made for the test and never the repository's: Stilion takes the update they make, with its notes in every
/// language; a wrong key, missing notes and an incomplete configuration stop them. Nothing is uploaded.
/// </summary>
public sealed class AppcastScriptTests: IDisposable {
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>Everything Markdown and XML could trip over.</summary>
    private const string German = "# Neu\n\n- **Größe** & <b> ]]> Ende\n- \"Zwei\"";

    private readonly SignedAppcast appcast = new();
    private readonly string folder = Directory.CreateTempSubdirectory("stilion-release-").FullName;

    public void Dispose() {
        appcast.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Keys => Path.Combine(folder, "keys");

    private string Notes => Path.Combine(folder, "notes");

    private string Installer => Path.Combine(folder, "output", "stilion-setup.exe");

    private string AppcastFile => Path.Combine(folder, "output", "appcast.xml");

    private static void SkipWithoutTheGenerator() => Assert.SkipUnless(
        Environment.GetEnvironmentVariable("PATH")!
            .Split(Path.PathSeparator)
            .Any(place => File.Exists(Path.Combine(place, "netsparkle-generate-appcast.exe"))),
        "netsparkle-generate-appcast isn't installed."
    );

    private void WriteNotes(string name, string text) {
        var path = Path.Combine(Notes, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>Notes in English and every other interface language, for versions 1.0.0.</summary>
    private void WriteEveryNote() {
        WriteNotes("1.0.0.md", "- English\r\n");
        foreach (var code in InterfaceLanguages.Codes.Where(code => code != InterfaceLanguages.English)) {
            WriteNotes($"1.0.0/{code}.md", code == "de" ? German.Replace("\n", "\r\n") + "\r\n" : $"- Notes in {code}: עברית, русский");
        }
    }

    /// <summary>
    /// Runs PowerShell with both modules, <paramref name="body"/> finding <paramref name="arguments"/> in <c>$args</c>.
    /// </summary>
    /// <returns>Whether nothing went wrong, and what it printed: the error's own words when something did.</returns>
    private async Task<(bool Worked, string Output)> RunAsync(string body, params string[] arguments) {
        var script = Path.Combine(folder, "run.ps1");
        await File.WriteAllTextAsync(script, $$"""
            $ErrorActionPreference = "Stop"
            [Console]::OutputEncoding = [Text.Encoding]::UTF8
            try {
                Import-Module '{{RepositoryFolder.Combine("installer", "Release.psm1")}}'
                Import-Module '{{RepositoryFolder.Combine("installer", "AppcastNotes.psm1")}}'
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
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var argument in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, .. arguments]) {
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

    private async Task ShouldBeRefused(string reason, string body, params string[] arguments) {
        var (worked, output) = await RunAsync(body, arguments);

        worked.Should().BeFalse();
        output.Should().Contain(reason);
    }

    // The whole way: made by the release script, served, and taken by Stilion with its own checks.
    [Fact]
    public async Task StilionTakesTheUpdateTheScriptMakes() {
        SkipWithoutTheGenerator();
        WriteEveryNote();
        appcast.WriteKeyPair(Keys);
        Directory.CreateDirectory(Path.GetDirectoryName(Installer)!);
        await File.WriteAllBytesAsync(Installer, appcast.Installer, Token);

        var (worked, output) = await RunAsync(
            "Assert-UpdateKey $args[0] $args[1]\n"
                + "$notes = Get-ReleaseNotes $args[2] $args[3] ($args[4] -split ' ')\n"
                + "New-Appcast $args[5] $args[3] $args[6] $args[0] $notes",
            Keys,
            appcast.PublicKey,
            Notes,
            SignedAppcast.NewerVersion,
            String.Join(' ', InterfaceLanguages.Codes.Where(code => code != InterfaceLanguages.English)),
            Installer,
            appcast.Server.AddressOf(SignedAppcast.AppcastPath).AbsoluteUri
        );

        worked.Should().BeTrue(output);
        output.Should().Be(AppcastFile);
        appcast.Server.Put(SignedAppcast.InstallerPath, appcast.Installer);
        appcast.Server.Put(SignedAppcast.AppcastPath, await File.ReadAllBytesAsync(AppcastFile, Token));
        appcast.PublishSignature(await File.ReadAllTextAsync(AppcastFile + UpdateService.SignatureSuffix, Token));
        foreach (var code in InterfaceLanguages.Codes) {
            var update = (await appcast.CreateService(language: code).CheckAsync(Token)).Update!;
            update.Version.Should().Be(new Version(SignedAppcast.NewerVersion));
            update.Address.Should().Be(appcast.Server.AddressOf(SignedAppcast.InstallerPath));
            update.ReleaseNotes.Should().Be(code switch {
                "en" => "• English",
                "de" => ReleaseNotes.ToPlainText(German),
                _ => $"• Notes in {code}: עברית, русский",
            });
        }

        var service = appcast.CreateService();
        var offer = (await service.CheckAsync(Token)).Update!;
        using (var downloaded = await service.DownloadAsync(offer, new CollectingProgress(), Token)) {
            downloaded.Should().NotBeNull();
        }

        // An installer someone put in its place, of the same size.
        var another = appcast.Installer.ToArray();
        another[0]++;
        appcast.Server.Put(SignedAppcast.InstallerPath, another);
        (await service.DownloadAsync(offer, new CollectingProgress(), Token)).Should().BeNull();
        using SignedAppcast other = new();
        (await appcast.CreateService(other.PublicKey).CheckAsync(Token)).Should().Be(UpdateCheckResult.Failed);
    }

    // Without the generator, so CI checks it too.
    [Fact]
    public async Task EveryTranslationIsAddedAsItIs() {
        WriteEveryNote();
        var file = Path.Combine(folder, "appcast.xml");
        const string original =
            """<?xml version="1.0" encoding="utf-8"?><rss version="2.0"><channel><item><description>- English</description></item></channel></rss>""";
        await File.WriteAllTextAsync(file, original, Token);

        var (worked, output) = await RunAsync("Add-ReleaseNotes $args[1] (Get-ReleaseNotes $args[0] 1.0.0.250 de, he)", Notes, file);

        worked.Should().BeTrue(output);
        (await File.ReadAllBytesAsync(file, Token))[0].Should().Be((byte)'<', "there is no byte order mark");
        var item = XDocument.Load(file).Root!.Element("channel")!.Element("item")!;
        item.Element("description")!.Value.Should().Be("- English");
        item.Elements(XName.Get("notes", LocalizedAppCastGenerator.NotesNamespace))
            .Select(notes => (notes.Attribute(XNamespace.Xml + "lang")!.Value, notes.Value))
            .Should().Equal(("de", German), ("he", "- Notes in he: עברית, русский"));
    }

    [Fact]
    public async Task EveryMissingOrEmptyNoteIsNamed() {
        WriteNotes("1.0.0.md", "- English");
        WriteNotes("1.0.0/de.md", " \n");

        var (worked, output) = await RunAsync("Get-ReleaseNotes $args[0] 1.0.0.250 de, fr", Notes);

        worked.Should().BeFalse();
        output.Should().Contain("de.md").And.Contain("fr.md").And.NotContain("1.0.0.md");
        await ShouldBeRefused("1.2.0.md", "Get-ReleaseNotes $args[0] 1.2.0.7 de", Notes);
    }

    [Fact]
    public async Task AVersionsOwnNotesComeBeforeThoseOfItsFirstThreeNumbers() {
        WriteEveryNote();
        WriteNotes("1.0.0.250.md", "- Mine");
        WriteNotes("1.0.0.250/de.md", "- Meine");

        const string body = "(Get-ReleaseNotes $args[0] $args[1] de).Values -join '|'";

        (await RunAsync(body, Notes, "1.0.0.250")).Output.Should().Be("- Mine|- Meine");
        (await RunAsync(body, Notes, "1.0.0.251")).Output.Should().StartWith("- English|# Neu");
    }

    [Fact]
    public async Task AKeyThatIsntStilionsIsRefused() {
        SkipWithoutTheGenerator();
        const string body = "Assert-UpdateKey $args[0] $args[1]";
        await ShouldBeRefused("Restore it from its backup", body, Keys, appcast.PublicKey);
        appcast.WriteKeyPair(Keys);
        (await RunAsync(body, Keys, appcast.PublicKey)).Should().Be((true, String.Empty));

        await ShouldBeRefused("isn't App.UpdatePublicKey", body, Keys, App.UpdatePublicKey);
        await ShouldBeRefused("isn't App.UpdatePublicKey", "Assert-UpdateKey $args[0] ''", Keys);
        await ShouldBeRefused("SPARKLE_PRIVATE_KEY", "$env:SPARKLE_PRIVATE_KEY = 'x'\n" + body, Keys, appcast.PublicKey);

        // The right public half, beside another pair's private one.
        using SignedAppcast other = new();
        other.WriteKeyPair(Keys);
        await File.WriteAllTextAsync(Path.Combine(Keys, "NetSparkle_Ed25519.pub"), appcast.PublicKey, Token);
        await ShouldBeRefused("may be of different pairs", body, Keys, appcast.PublicKey);
    }

    [Theory]
    [InlineData(null, "There is no")]
    [InlineData("""{ "SshHost": "server" }""", "RemotePath")]
    [InlineData("""{ "SshHost": " ", "RemotePath": "/srv/" }""", "SshHost")]
    [InlineData("""{ "SshHost": "-oProxyCommand=x", "RemotePath": "/srv/" }""", "SshHost")]
    public async Task AnIncompleteUploadConfigurationIsRefused(string? configuration, string reason) {
        var file = Path.Combine(folder, "deploy.json");
        if (configuration is not null) {
            await File.WriteAllTextAsync(file, configuration, Token);
        }

        await ShouldBeRefused(reason, "Get-DeployTarget $args[0]", file);
    }

    [Fact]
    public async Task TheAppcastIsUploadedLast() {
        var file = Path.Combine(folder, "deploy.json");
        await File.WriteAllTextAsync(file, """{ "SshHost": "server", "RemotePath": "/srv/stilion/" }""", Token);

        var (_, output) = await RunAsync(@"(Get-UploadArguments o\setup.exe o\appcast.xml (Get-DeployTarget $args[0])) -join '|'", file);

        output.Should().Be(@"-o|BatchMode=yes|o\setup.exe|o\appcast.xml.signature|o\appcast.xml|server:/srv/stilion/");
    }

    [Fact]
    public async Task TheScriptReadsTheAppsConstants() {
        var file = RepositoryFolder.Combine("src", "Stilion", "Utils", "Constants", "App.cs");

        const string body = "Get-AppConstant $args[0] $args[1]";

        (await RunAsync(body, file, nameof(App.AppcastUrl))).Output.Should().Be(App.AppcastUrl);
        (await RunAsync(body, file, nameof(App.UpdatePublicKey))).Output.Should().Be(App.UpdatePublicKey);
        await ShouldBeRefused("no constant named Missing", body, file, "Missing");
    }
}
