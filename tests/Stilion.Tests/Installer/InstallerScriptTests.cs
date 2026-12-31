using AwesomeAssertions;
using Oire.Stilion.Utils;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// The installer's script and message files, read as text: what they must have in common with the app and with
/// each other. Whether they compile, Build-Installer.ps1 shows; what they do, Test-Installer.ps1.
/// </summary>
public sealed class InstallerScriptTests {
    private static readonly string Folder = RepositoryFolder.Combine("installer");
    private static readonly string Script = File.ReadAllText(Path.Combine(Folder, "stilion.iss"));

    public static TheoryData<string> Languages => [.. InterfaceLanguages.Codes];

    [Fact]
    public void TheStartMenuShortcutIsTheOneWindowsNotificationsNeed() {
        var shortcut = SectionLines("Icons").Should().ContainSingle().Subject;

        shortcut.Should().Contain($@"Name: ""{{autoprograms}}\{Path.ChangeExtension(App.ToastShortcutPath, null)}"";");
        shortcut.Should().Contain($@"AppUserModelID: ""{App.AppUserModelId}""");
        shortcut.Should().Contain(@"Filename: ""{app}\{#MyAppExeName}"";");
    }

    [Fact]
    public void TheNamesAreTheApps() {
        Script.Should().Contain($"#define MyAppName \"{App.Name}\"\n")
            .And.Contain($"#define MyAppCompany \"{App.ManufacturerNameShort}\"\n")
            .And.Contain($"#define MyAppExeName \"{App.CommandName}.exe\"\n");
    }

    [Fact]
    public void TheInstallerHasTheAppsIcon() {
        const string setting = "SetupIconFile=";
        var line = Script.Split('\n').Should().ContainSingle(line => line.StartsWith(setting)).Subject;

        Path.GetFullPath(line[setting.Length..], Folder)
            .Should().Be(Path.GetFullPath(RepositoryFolder.Combine("src", "Stilion", "Icon", "stilion.ico")));
        Script.Should().Contain("\nUninstallDisplayIcon={app}\\{#MyAppExeName}\n", "Windows' list of apps shows it");
    }

    // As https://github.com/Oire/plan-cake and https://github.com/Oire/sic show theirs.
    [Fact]
    public void WindowsListOfAppsHasTheVersionInTheName() =>
        Script.Should().Contain("\nUninstallDisplayName={#MyAppName} {#MyAppVersion}\n");

    // The app finds its installation by the first, and tells the installer to update it with the others.
    [Fact]
    public void TheInstallerAndTheAppKnowEachOther() {
        Script.Should().Contain($"\nAppId={{{App.InstallerId}\n")
            .And.Contain($"#define UpdateParameter \"{App.UpdateParameter}\"\n")
            .And.Contain($"#define UpdatingMutex \"{App.UpdatingMutex}\"\n")
            .And.Contain($"#define InstallerMutex \"{App.InstallerMutex}\"\n");
    }

    // The layout of docs/plans/completed/003-first-release.md, which later phases add to.
    [Fact]
    public void InstallsEveryFileOfTheLayout() => SectionLines("Files")
        .Select(line => (Source: Parameter(line, "Source"), Folder: Parameter(line, "DestDir")))
        .Should().BeEquivalentTo([
            (@"{#PublishFolder}\{#MyAppExeName}", "{app}"),
            (@"..\artifacts\tools\ripgrep\win-x64\rg.exe", "{app}"),
            (@"bin\stilion.cmd", @"{app}\bin"),
            (@"bin\stilion", @"{app}\bin"),
            (@"..\LICENSE", "{app}"),
            (@"..\THIRD-PARTY-NOTICES.md", "{app}"),
        ]);

    [Fact]
    public void HasTheInterfacesLanguages() {
        var codes = SectionLines("Languages").Select(line => Parameter(line, "Name"));

        codes.Should().BeEquivalentTo(InterfaceLanguages.Codes);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EachLanguageHasInnoSetupsMessagesThenStilions(string code) {
        var files = Parameter(
            SectionLines("Languages").Single(line => Parameter(line, "Name") == code),
            "MessagesFile"
        ).Split(',');

        files.Should().HaveCount(2);
        files[0].Should().StartWith("compiler:");
        files[1].Should().Be($@"Languages\Custom.{code}.isl");
    }

    // The compiler takes a message a language lacks for an error only where the script names it in {cm:...}.
    [Theory]
    [MemberData(nameof(Languages))]
    public void EachLanguageHasEveryMessage(string code) {
        var messages = Messages(code);

        messages.Keys.Should().BeEquivalentTo(Messages(InterfaceLanguages.English).Keys);
        messages.Values.Should().NotContain(String.Empty);
        messages["OpenWithStilion"].Should().Contain(App.Name);
        messages["AddToExplorerMenu"].Should().Contain(messages["OpenWithStilion"], "the task says the command's name");
        messages["AddToPath"].Should().Contain(App.CommandName).And.Contain("PATH");
        messages["RemoveSettings"].Should().Contain("%n%n", "the question comes first, then what it deletes");
    }

    // The compiler reads a file without one in the ANSI code page.
    [Fact]
    public void EveryScriptStartsWithAByteOrderMark() {
        string[] files = [
            .. Directory.GetFiles(Folder, "*.iss", SearchOption.AllDirectories),
            .. Directory.GetFiles(Folder, "*.isl", SearchOption.AllDirectories),
        ];

        files.Should().HaveCountGreaterThan(6);
        files.Where(file => !File.ReadAllBytes(file).AsSpan().StartsWith("\uFEFF"u8)).Should().BeEmpty();
    }

    [Fact]
    public void WhatSignsAndUploadsIsIgnoredByGit() => File.ReadAllLines(RepositoryFolder.Combine(".gitignore"))
        .Should().Contain(["keys/", "installer/signing.json", "installer/deploy.json", "installer/Output/"]);

    private static Dictionary<string, string> Messages(string code) =>
        File.ReadAllLines(Path.Combine(Folder, "Languages", $"Custom.{code}.isl"))
            .Where(line => line.Contains('=') && !line.StartsWith(';'))
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1]);

    /// <summary>The entries of a <c>[Section]</c>, without comments and blank lines.</summary>
    private static List<string> SectionLines(string section) => [
        .. Script.Split('\n')
            .SkipWhile(line => line != $"[{section}]")
            .Skip(1)
            .TakeWhile(line => !line.StartsWith('['))
            .Where(line => line.Length > 0 && !line.StartsWith(';')),
    ];

    /// <summary>The value of an entry's parameter, <c>Name: "value"</c>, without its quotes.</summary>
    private static string Parameter(string line, string name) =>
        line.Split("; ").Single(part => part.StartsWith($"{name}: ", StringComparison.Ordinal))[(name.Length + 2)..].Trim('"');
}
