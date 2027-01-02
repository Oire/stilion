using System.Diagnostics;
using AwesomeAssertions;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Utils;
using App = Oire.Stilion.Utils.Constants.App;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;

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

    // The exe says the same, and Windows shows one or the other.
    [Fact]
    public void OpenWithCallsStilionWhatTheProgramDescribesItselfAs() {
        var description = FileVersionInfo.GetVersionInfo(typeof(App).Assembly.Location);

        description.FileDescription.Should().Be("Stilion Code Editor");
        description.ProductName.Should().Be(App.Name);
        Script.Should().Contain($"#define MyAppFriendlyName \"{description.FileDescription}\"\n");
    }

    [Fact]
    public void RegistersStilionInOpenWithAndTakesAllOfItAwayAgain() {
        const string key = @"Software\Classes\Applications\{#MyAppExeName}";
        var entries = SectionLines("Registry").Where(line => line.Contains(@"\Applications")).ToList();

        entries.Should().Equal(
            @"Root: HKA; Subkey: ""Software\Classes\Applications""; Flags: uninsdeletekeyifempty",
            $@"Root: HKA; Subkey: ""{key}""; ValueType: string; ValueName: ""FriendlyAppName""; ValueData: ""{{#MyAppFriendlyName}}""; Flags: uninsdeletekey",
            $@"Root: HKA; Subkey: ""{key}\DefaultIcon""; ValueType: string; ValueName: """"; ValueData: ""{{app}}\{{#MyAppExeName}},0""",
            $@"Root: HKA; Subkey: ""{key}\shell\open\command""; ValueType: string; ValueName: """"; ValueData: """"""{{app}}\{{#MyAppExeName}}"""" """"%1""""""",
            $@"Root: HKA; Subkey: ""{key}\SupportedTypes""; ValueType: none; Flags: deletekey",
            $@"Root: HKA; Subkey: ""{key}\SupportedTypes""; ValueType: string; ValueName: ""{{#Copy(Rest, 1, Pos("" "", Rest) - 1)}}""; ValueData: """""
        );
    }

    [Fact]
    public void OpenWithHasEachExtensionOnce() {
        var types = DefinedList("OpenWithTypes");

        types.Should().OnlyHaveUniqueItems().And.AllSatisfy(type => type.Should().MatchRegex(@"^\.[a-z0-9]+$"));
        types.Should().StartWith(FileKindCatalog.GetKinds().SelectMany(kind => kind.Extensions), "these Stilion can be made to open");
        types.Should().Contain(
            [".bat", ".cmd", ".js", ".py", ".ps1", ".html", ".svg", ".xspf", ".csproj", ".ts"],
            "Stilion never becomes the default for these, but Open with has it"
        );
        types.Should().NotContain([".sln", ".slnx"], "a solution is Visual Studio's");
    }

    [Fact]
    public void RegistersTheAppsKindsOfFilesAndTakesThemAwayAgain() {
        const string key = @"Software\Classes\{#ProgIdPrefix}{#FileKind}";
        var entries = SectionLines("Registry").Where(line => line.Contains("FileKind") && !line.StartsWith('#'));
        string[] progIds = [.. FileKindCatalog.GetKinds().Select(kind => kind.ProgId), FileKindCatalog.OtherProgId];

        Script.Should().Contain($"#define ProgIdPrefix \"{App.ProgIdPrefix}\"\n");
        DefinedList("FileKinds").Select(kind => App.ProgIdPrefix + kind).Should().Equal(progIds);
        entries.Should().Equal(
            $@"Root: HKA; Subkey: ""{key}""; ValueType: string; ValueName: """"; ValueData: ""{{cm:FileType{{#FileKind}}}}""; Flags: uninsdeletekey",
            $@"Root: HKA; Subkey: ""{key}\DefaultIcon""; ValueType: string; ValueName: """"; ValueData: ""{{app}}\{{#MyAppExeName}},0""",
            $@"Root: HKA; Subkey: ""{key}\shell\open\command""; ValueType: string; ValueName: """"; ValueData: """"""{{app}}\{{#MyAppExeName}}"""" """"%1"""""""
        );
    }

    // File Explorer shows it in the Type column, which screen readers read.
    [Theory]
    [MemberData(nameof(Languages))]
    public void EachKindOfFileHasATypeNameOfItsOwn(string code) {
        const string prefix = "FileType";
        var names = Messages(code).Where(message => message.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();

        names.Select(name => name.Key[prefix.Length..]).Should().Equal(DefinedList("FileKinds"));
        names.Select(name => name.Value).Should().OnlyHaveUniqueItems();
    }

    // An extension's own key holds its default program and the others that open it. Registering Stilion there, or in
    // Capabilities, has Windows ask about files that opened without a question before.
    [Fact]
    public void RegistersNothingForAnyExtension() {
        var entries = SectionLines("Registry").Where(line => !line.StartsWith('#')).ToList();

        entries.Select(line => Parameter(line, "Subkey"))
            .Should().OnlyContain(key => key.StartsWith(@"Software\Classes\", StringComparison.Ordinal) && !key.Contains('.'));
        entries.Should().NotContain(line => line.Contains("OpenWithProgids") || line.Contains("Capabilities")
            || line.Contains("RegisteredApplications"));
    }

    // What Stilion registered is in this list alone, which the uninstaller goes by.
    [Fact]
    public void TheUninstallerLooksWhereStilionListsWhatItRegistered() {
        Script.Should().Contain($"#define CapabilitiesKey \"{App.CapabilitiesKey}\"\n");
        Script.Split("procedure CurUninstallStepChanged(")[1].Split("usPostUninstall")[0]
            .Should().Contain("RemoveAssociations;", "the shell is told of it once Windows' own part is done");
    }

    // PowerShell's New-Item -Force makes a key again that is there, without what other programs had in it.
    [Fact]
    public void NoScriptReachesTheRegistryThroughPowerShellsOwnDrives() {
        string[] drives = ["HKCU:", "HKLM:", "HKCR:", "Registry::"];
        string[] scripts = [
            .. Directory.GetFiles(Folder, "*.ps*1", SearchOption.AllDirectories),
            .. Directory.GetFiles(RepositoryFolder.Combine("scripts"), "*.ps*1", SearchOption.AllDirectories),
        ];

        scripts.Should().HaveCountGreaterThan(6);
        scripts.Where(script => drives.Any(drive => File.ReadAllText(script).Contains(drive, StringComparison.OrdinalIgnoreCase)))
            .Should().BeEmpty();
    }

    // Both only when the user is there to check the boxes: Stilion updates itself silently.
    [Fact]
    public void TheLastPageOffersToLaunchStilionAndToChooseItsFiles() {
        // The code comes after it, in no section of its own.
        SectionLines("Run").Where(line => line.StartsWith("Filename: ", StringComparison.Ordinal)).Should().Equal(
            @"Filename: ""{app}\{#MyAppExeName}""; Description: ""{cm:LaunchProgram,{#MyAppName}}""; Flags: nowait postinstall skipifsilent",
            $@"Filename: ""{{app}}\{{#MyAppExeName}}""; Parameters: ""{CommandLine.FileAssociations}""; Description: ""{{cm:ChooseFiles}}""; "
                + "Flags: nowait postinstall skipifsilent runasoriginaluser unchecked"
        );
    }

    [Fact]
    public void FileExplorerReadsTheAssociationsAgainAfterwards() =>
        Script.Should().Contain("\nChangesAssociations=yes\n");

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
        messages["ChooseFiles"].Should().Contain(App.Name);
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

    /// <summary>
    /// The words of a <c>#define</c> over several lines. The script takes one off after the other, up to the space
    /// after it, so each line must end with one.
    /// </summary>
    private static string[] DefinedList(string name) {
        var lines = Script.Split('\n')
            .SkipWhile(line => !line.StartsWith($"#define {name} ", StringComparison.Ordinal))
            .Skip(1)
            .TakeWhile(line => line.StartsWith("  ", StringComparison.Ordinal))
            .Select(line => line.Split('"')[1])
            .ToList();

        lines.Should().NotBeEmpty().And.OnlyContain(line => line.EndsWith(' '));
        return String.Concat(lines).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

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
