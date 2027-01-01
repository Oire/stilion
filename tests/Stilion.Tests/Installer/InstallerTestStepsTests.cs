using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Services.Associations;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// The steps <c>Test-Installer.ps1</c> runs as administrator (<c>installer/tests/TestSteps.ps1</c>), run here without
/// those rights: in a folder of the test's own, on a registry file no one else has open, with a stand-in for every
/// program they start. What another program could have changed is refused, what they install and put back is only the
/// test's, and nothing of theirs is left. The script itself is never run, since it installs Stilion.
/// </summary>
public sealed class InstallerTestStepsTests: IDisposable {
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The steps, then everything of the computer's they would touch replaced. <c>setup.exe</c> and
    /// <c>unins000.exe</c> are files that aren't programs, and <c>Invoke-Program</c> does what they would.
    /// </summary>
    private const string Setting = """
        $scope = $scopes.AllUsers
        $scope.TestFolder = "$folder\Stilion.InstallerTest"
        $scope.InstallFolder = "$($scope.TestFolder)\Stilion"
        $scope.Programs = "$folder\Programs"
        $scope.EnvironmentKey = "Environment"
        Add-Type -TypeDefinition @'
        using System;
        using System.ComponentModel;
        using System.Runtime.InteropServices;
        using Microsoft.Win32;
        using Microsoft.Win32.SafeHandles;
        public static class PrivateHive {
            [DllImport("advapi32", CharSet = CharSet.Unicode)]
            private static extern int RegLoadAppKeyW(string file, out SafeRegistryHandle key, int access, int options, int reserved);
            public static RegistryKey Open(string file) {
                var error = RegLoadAppKeyW(file, out var key, 0xF003F, 1, 0);
                if (error != 0) { throw new Win32Exception(error); }
                return RegistryKey.FromHandle(key);
            }
        }
        '@
        $scope.Hive = [PrivateHive]::Open("$folder\hive.dat")
        $expandable = 2
        $original = [pscustomobject]@{ Type = $expandable; Data = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes("%A%;C:\B;`0")) }
        $scope.Hive.CreateSubKey("Environment").Dispose()
        Write-StoredValue $scope.Hive "Environment" "Path" $original

        # A real Stilion's command in the menu, and another application in Open with.
        $others = $menuKeys[0], "Software\Classes\Applications\other.exe"
        $scope.Hive.CreateSubKey("$($others[0])\command").SetValue("", '"C:\Program Files\Oire\Stilion\stilion.exe" "%1"')
        $scope.Hive.CreateSubKey("$($others[1])\shell\open\command").SetValue("", '"C:\Other\other.exe" "%1"')

        $setup = "$folder\setup.exe"
        [IO.File]::WriteAllText($setup, "the installer")
        $hash = (Get-FileHash $setup).Hash
        $ran = [Collections.Generic.List[string]]::new()
        $uninstallerWorks = $true
        function Invoke-Program([string]$Path, [string[]]$Arguments, [string]$Verb) {
            if ($Verb) { throw "Nothing may ask for administrator rights here." }
            $ran.Add([IO.Path]::GetRelativePath($scope.TestFolder, $Path))
            if ((Split-Path $Path -Leaf) -eq "setup.exe") {
                if ([IO.File]::ReadAllText($Path) -ne "the installer") { throw "Another installer." }
                New-Item -ItemType Directory $scope.InstallFolder | Out-Null
                Set-Content "$($scope.InstallFolder)\unins000.exe" "not a program"
                $scope.Hive.CreateSubKey($uninstallKey).SetValue("InstallLocation", "$($scope.InstallFolder)\")
                $scope.Hive.CreateSubKey("$openWithKey\shell\open\command").SetValue("", "`"$($scope.InstallFolder)\stilion.exe`" `"%1`"")
                foreach ($key in $kindKeys) { $scope.Hive.CreateSubKey("$key\shell\open\command").SetValue("", "`"$($scope.InstallFolder)\stilion.exe`" `"%1`"") }
                $scope.Hive.OpenSubKey("Environment", $true).SetValue("Path", "%A%;C:\B;$($scope.InstallFolder)\bin;", "ExpandString")
            } elseif ($uninstallerWorks) {
                Remove-Item $scope.InstallFolder -Recurse
                $scope.Hive.DeleteSubKeyTree($uninstallKey)
                foreach ($key in @($openWithKey) + $kindKeys) { $scope.Hive.DeleteSubKeyTree($key) }
                Write-StoredValue $scope.Hive "Environment" "Path" $original
            } else {
                Remove-Item "$($scope.InstallFolder)\unins000.exe"
                return 1
            }
            0
        }
        function Show-State {
            "ran: $($ran -join ', ')"
            "folder: $(Test-Path $scope.TestFolder)"
            "installed: $((@($uninstallKey, $openWithKey) + $kindKeys | Where-Object { Test-RegistryKey $scope $_ }).Count)"
            "same PATH: $(Test-SameValue $original (Read-Path $scope))"
            "others: $(($others | Where-Object { Test-RegistryKey $scope $_ }).Count)"
        }

        """;

    private readonly string folder = Directory.CreateTempSubdirectory("stilion-steps-").FullName;

    // Windows lets go of the registry file a moment after the PowerShell that had it has ended.
    public void Dispose() => FolderDeleter.Delete(folder);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Installer(params string[] parts) => RepositoryFolder.Combine(["installer", .. parts]);

    private static async Task<(int ExitCode, string Output)> StartAsync(IEnumerable<string> arguments) {
        ProcessStartInfo start = new("pwsh", arguments) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using var process = Process.Start(start)!;
        try {
            var output = await process.StandardOutput.ReadToEndAsync(Token).WaitAsync(Limit, Token);
            await process.WaitForExitAsync(Token).WaitAsync(Limit, Token);
            return (process.ExitCode, output.Trim().ReplaceLineEndings("\n"));
        } catch {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    /// <summary>Runs <paramref name="body"/> in PowerShell after the steps, and gives what it printed.</summary>
    private async Task<string[]> RunAsync(string body) {
        var script = Path.Combine(folder, "run.ps1");
        await File.WriteAllTextAsync(script, $$"""
            $ErrorActionPreference = "Stop"
            [Console]::OutputEncoding = [Text.Encoding]::UTF8
            $folder = '{{folder}}'
            $testName = "Stilion.InstallerTest"
            $appId = "{00000000-0000-0000-0000-000000000000}"
            $TimeoutSeconds = 20
            $registryBytes = Get-Content '{{Installer("tests", "RegistryBytes.cs")}}' -Raw
            $steps = Get-Content '{{Installer("tests", "TestSteps.ps1")}}' -Raw
            Add-Type -TypeDefinition $registryBytes
            . ([scriptblock]::Create($steps))
            {{body}}
            """, Token);
        var (exitCode, output) = await StartAsync(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script]);
        exitCode.Should().Be(0, output);
        return output.Split('\n');
    }

    // Program Files' own folder is only administrators', and Oire's holds the user's programs.
    [Fact]
    public async Task WhatIsInstalledForEveryUserGoesWhereOnlyAdministratorsCanWrite() {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        (await RunAsync("$machineFolder; $scopes.AllUsers.TestFolder; $scopes.AllUsers.InstallFolder")).Should().Equal(
            Path.Combine(programFiles, "Stilion.InstallerTest"),
            Path.Combine(programFiles, "Stilion.InstallerTest"),
            Path.Combine(programFiles, "Stilion.InstallerTest", "Stilion")
        );
    }

    // A kind it didn't know would stay behind after a run that was cut short.
    [Fact]
    public async Task ItKnowsTheKeyOfEachKindOfFile() => (await RunAsync("$kindKeys")).Should().Equal(
        FileKindCatalog.GetKinds().Select(kind => kind.ProgId).Append(FileKindCatalog.OtherProgId)
            .Select(progId => $@"Software\Classes\{progId}")
    );

    // Each way an installer could make Windows ask about a type, and the kinds' own keys, which don't.
    [Fact]
    public async Task ItSeesWhateverIsRegisteredForAnExtension() {
        var output = await RunAsync(Setting + """
            $other = "Software\Classes\.stilion-other"
            $scope.Hive.CreateSubKey("$other\OpenWithProgids").SetValue("Other.File", "")
            $before = Get-Associations $scope ".stilion-test", ".stilion-other"
            $before
            function Show-Change { (Get-Associations $scope ".stilion-test", ".stilion-other") -cne $before }
            $scope.Hive.CreateSubKey($kindKeys[0]).SetValue("", "Text file")
            Show-Change
            $scope.Hive.OpenSubKey("$other\OpenWithProgids", $true).SetValue("Oire.Stilion.PlainText", "")
            Show-Change
            $scope.Hive.OpenSubKey("$other\OpenWithProgids", $true).DeleteValue("Oire.Stilion.PlainText")
            $scope.Hive.CreateSubKey("Software\RegisteredApplications").SetValue("Stilion", "Software\Oire\Stilion\Capabilities")
            Show-Change
            $scope.Hive.DeleteSubKey("Software\RegisteredApplications")
            $scope.Hive.OpenSubKey($other, $true).SetValue("", "Oire.Stilion.PlainText")
            Show-Change
            $scope.Hive.OpenSubKey($other, $true).DeleteValue("")
            Show-Change
            """);

        output.Should().Equal(
            ".stilion-test False  []",
            ".stilion-other True  [Other.File]",
            "capabilities: ",
            "False",
            "True",
            "True",
            "True",
            "False"
        );
    }

    // What the uninstaller's check goes by: types made up for the test, registered as Stilion registers the user's, and
    // everything else in the same keys kept.
    [Fact]
    public async Task ItRegistersTypesOfItsOwnAndTakesThemAwayAgain() {
        var output = await RunAsync(Setting + """
            function Get-Everything($Key, [string]$Path) {
                foreach ($name in $Key.GetValueNames() | Sort-Object) { "$Path|$name=$($Key.GetValue($name))" }
                foreach ($name in $Key.GetSubKeyNames() | Sort-Object) { Get-Everything $Key.OpenSubKey($name) "$Path\$name" }
            }
            Set-RegistryValue $scope "Software\RegisteredApplications" "Other" "Software\Other\Capabilities"
            Set-RegistryValue $scope "Software\Oire\PlanCake" "Theme" "dark"
            $before = (Get-Everything $scope.Hive "") -join "`n"
            "nothing: $(@(Get-TestAssociations $scope).Count), $(@(Remove-TestAssociations $scope).Count)"
            Add-TestAssociations $scope
            Add-TestAssociations $scope
            Get-TestAssociations $scope
            (Get-Everything $scope.Hive "").Where({ $_ -in $before.Split("`n") }).Count -eq $before.Split("`n").Count
            Remove-TestAssociations $scope -ListOnly
            @(Get-TestAssociations $scope).Count
            (Remove-TestAssociations $scope).Count
            (Get-Everything $scope.Hive "") -join "`n" -ceq $before
            """);

        output.Should().Equal(
            "nothing: 0, 0",
            ".stilion-installer-test [Oire.Stilion.OtherExtensions]",
            ".stilion-installer-test-shared [Oire.Stilion.OtherExtensions,Other.File]",
            "list [.stilion-installer-test,.stilion-installer-test-shared]",
            "registered",
            "True",
            "Deleted what was left of the test's type of file: .stilion-installer-test",
            "Deleted what was left of the test's type of file: .stilion-installer-test-shared",
            "4",
            "2",
            "True"
        );
    }

    // After a run cut short, when the user has installed Stilion meanwhile.
    [Fact]
    public async Task PuttingBackTakesItsOwnTypesOutOfAListThatHasOthers() {
        var output = await RunAsync(Setting + """
            Set-RegistryValue $scope "$capabilitiesKey\FileAssociations" ".cs" "Oire.Stilion.CSharp"
            Set-RegistryValue $scope "Software\Classes\.cs\OpenWithProgids" "Oire.Stilion.CSharp" ""
            Add-TestAssociations $scope
            (Restore-Scope $scope @{ AllUsers = $original }).Count
            Get-TestAssociations $scope
            Get-RegistryValueNames $scope "Software\Classes\.cs\OpenWithProgids"
            """);

        output.Should().Equal("2", "list [.cs]", "registered", "Oire.Stilion.CSharp");
    }

    [Fact]
    public async Task ItInstallsFromACopyAndUninstallingLeavesNothing() {
        var output = await RunAsync(Setting + """
            Invoke-Step { Install-ForEveryUser $setup $hash "path" }
            Show-State
            Invoke-Step { Uninstall-ForEveryUser }
            Show-State
            """);

        output.Should().Equal(
            "0",
            "ran: setup.exe",
            "folder: True",
            "installed: 18",
            "same PATH: False",
            "others: 2",
            "0",
            @"ran: setup.exe, Stilion\unins000.exe",
            "folder: False",
            "installed: 0",
            "same PATH: True",
            "others: 2"
        );
    }

    [Fact]
    public async Task AnInstallerChangedSinceTheTestStartedIsntRun() {
        var output = await RunAsync(Setting + """
            [IO.File]::WriteAllText($setup, "another one")
            Invoke-Step { Install-ForEveryUser $setup $hash "path" }
            Show-State
            """);

        output.Should().Equal("101", "ran: ", "folder: False", "installed: 0", "same PATH: True", "others: 2");
    }

    [Fact]
    public async Task NothingIsInstalledWhenTheFolderIsThereAlready() {
        var output = await RunAsync(Setting + """
            New-Item -ItemType Directory $scope.TestFolder | Out-Null
            Set-Content "$($scope.TestFolder)\kept.txt" "kept"
            Invoke-Step { Install-ForEveryUser $setup $hash "path" }
            Show-State
            Test-Path "$($scope.TestFolder)\kept.txt"
            Get-Content "$($scope.TestFolder)\error.txt"
            """);

        output[..7].Should().Equal("100", "ran: ", "folder: True", "installed: 0", "same PATH: True", "others: 2", "True");
        output[7].Should().Contain("already exists");
    }

    // A run cut short, with an uninstaller that works and with one that leaves everything.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItPutsBackWhatTheTestDidAndNothingElse(bool uninstallerWorks) {
        var output = await RunAsync(Setting + $$"""
            $uninstallerWorks = ${{uninstallerWorks}}
            $null = Invoke-Step { Install-ForEveryUser $setup $hash "path" }
            $listed = @(Restore-Scope $scope (Get-Content "$($scope.TestFolder)\state.json" -Raw | ConvertFrom-Json) -ListOnly)
            "$($listed.Count), still installed: $(Test-RegistryKey $scope $uninstallKey)"
            Invoke-Step { Restore-ForEveryUser }
            Show-State
            """);

        output.Should().Equal(
            "19, still installed: True",
            "0",
            @"ran: setup.exe, Stilion\unins000.exe",
            "folder: False",
            "installed: 0",
            "same PATH: True",
            "others: 2"
        );
    }

    // Cut short before anything was installed.
    [Fact]
    public async Task WithNothingInstalledItOnlyDeletesTheFolder() {
        var output = await RunAsync(Setting + """
            New-Item -ItemType Directory $scope.TestFolder | Out-Null
            Invoke-Step { Restore-ForEveryUser }
            Show-State
            """);

        output.Should().Equal("0", "ran: ", "folder: False", "installed: 0", "same PATH: True", "others: 2");
    }

    // What the script has PowerShell do as administrator, done here without: a harmless step.
    [Fact]
    public async Task StepsChangedOnTheWayArentRun() {
        var steps = Path.Combine(folder, "it's.ps1");
        var ran = Path.Combine(folder, "ran.txt");
        var arguments = await RunAsync($$"""
            $step = "Add-Content '{{ran}}' (`$env:PSModulePath + '|' + `$machineFolder); 7"
            New-AdministratorArguments $step '{{steps.Replace("'", "''")}}' $steps $registryBytes
            """);
        String.Join(' ', arguments).Length.Should().BeLessThan(8000, "Windows limits a command line");

        (await StartAsync(arguments)).ExitCode.Should().Be(7);
        var parts = (await File.ReadAllTextAsync(ran, Token)).Trim().Split('|');
        parts[0].Should().EndWith(@"\Modules").And.NotContain(";", "a module of the user's own would be loaded");
        parts[1].Should().EndWith("Stilion.InstallerTest");

        await File.AppendAllTextAsync(steps, "\n# changed", Token);
        (await StartAsync(arguments)).ExitCode.Should().Be(101);
        (await File.ReadAllLinesAsync(ran, Token)).Should().ContainSingle("the changed file didn't run");
    }

    // One way to those rights, through PowerShell's own folder and the hash; a file by its name is anyone's to change.
    [Fact]
    public void TheScriptAsksForAdministratorRightsInOnePlaceAlone() {
        var script = File.ReadAllLines(Installer("Test-Installer.ps1"));

        script.Where(line => line.Contains("RunAs", StringComparison.OrdinalIgnoreCase)).Should().ContainSingle();
        script.Should().ContainSingle(line => line.Contains(@"Invoke-Program ""$PSHOME\pwsh.exe"" ("));
        script.Should().NotContain(line => line.Contains("\"-File\"") || line.Contains("Start-Process"));
    }
}
