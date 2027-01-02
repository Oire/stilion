using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Microsoft.Win32;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Services.Associations;

/// <summary>
/// What is read from the registry and written to it, in a key of the test's own that stands for both of its roots, and what
/// Windows itself answers, for an extension and programs made up for the test. The user's associations are never touched,
/// and all of it is deleted at the end.
/// </summary>
public sealed class WindowsAssociationRegistryTests: IDisposable {
    private const string CSharp = $"{App.ProgIdPrefix}CSharp";
    private const string Classes = @"Software\Classes";
    private const string FileExtensions = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";

    private readonly string rootName = $@"Software\Stilion.Tests.{Guid.NewGuid():N}";
    private readonly RegistryKey root;
    private readonly RegistryKey user;
    private readonly RegistryKey machine;
    private readonly WindowsAssociationRegistry registry;

    public WindowsAssociationRegistryTests() {
        root = Registry.CurrentUser.CreateSubKey(rootName);
        user = root.CreateSubKey("User");
        machine = root.CreateSubKey("Machine");
        registry = new WindowsAssociationRegistry(user, machine);
    }

    public void Dispose() {
        user.Dispose();
        machine.Dispose();
        root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(rootName, throwOnMissingSubKey: false);
    }

    private static void Write(RegistryKey under, string path, string? name = null, string value = "") {
        using var key = under.CreateSubKey(path);
        key.SetValue(name, value);
    }

    /// <summary>Every value below a key, as <c>path|name=value</c>, and every key with nothing in it.</summary>
    private static List<string> ListAll(RegistryKey key, string path = "") => [
        .. key.GetValueNames().Order(StringComparer.Ordinal).Select(name => $"{path}|{name}={key.GetValue(name)}"),
        .. key.ValueCount == 0 && key.SubKeyCount == 0 && path.Length > 0 ? [path] : (string[])[],
        .. key.GetSubKeyNames().Order(StringComparer.Ordinal).SelectMany(name => {
            using var child = key.OpenSubKey(name)!;
            return ListAll(child, path.Length == 0 ? name : $@"{path}\{name}");
        }),
    ];

    // --- Writing ---

    [Fact]
    public void RegisteringWritesStilionsValuesAndNoDefault() {
        registry.Register(".cs", CSharp, "An editor");

        ListAll(user).Should().Equal(
            $@"{Classes}\.cs\OpenWithProgids|{CSharp}=",
            @"Software\Oire\Stilion\Capabilities|ApplicationDescription=An editor",
            $@"Software\Oire\Stilion\Capabilities\FileAssociations|.cs={CSharp}",
            @"Software\RegisteredApplications|Stilion=Software\Oire\Stilion\Capabilities"
        );
        ListAll(machine).Should().BeEmpty();
        registry.ReadOwnList().Should().Equal(new Dictionary<string, string> { [".cs"] = CSharp });
    }

    [Fact]
    public void TakingTheLastTypeAwayLeavesNothing() {
        registry.Register(".cs", CSharp, "An editor");
        registry.Register(".foo", FileKindCatalog.OtherProgId, "An editor");

        registry.Unregister(".cs");
        ListAll(user).Should().Equal(
            $@"{Classes}\.foo\OpenWithProgids|{FileKindCatalog.OtherProgId}=",
            @"Software\Oire\Stilion\Capabilities|ApplicationDescription=An editor",
            $@"Software\Oire\Stilion\Capabilities\FileAssociations|.foo={FileKindCatalog.OtherProgId}",
            @"Software\RegisteredApplications|Stilion=Software\Oire\Stilion\Capabilities"
        );

        registry.Unregister(".foo");
        // The keys that were there before any of it, or that Windows has in every registry, hold nothing of Stilion's.
        ListAll(user).Should().Equal(Classes, @"Software\RegisteredApplications");
    }

    // A key made again rather than opened would come back empty: its programs would be gone.
    [Fact]
    public void WhatOtherProgramsHaveInTheSameKeysSurvives() {
        Write(user, $@"{Classes}\.cs", value: "Other.CSharp");
        Write(user, $@"{Classes}\.cs", "PerceivedType", "text");
        Write(user, $@"{Classes}\.cs\OpenWithProgids", "Other.CSharp");
        Write(user, $@"{Classes}\.cs\ShellNew", "NullFile");
        Write(user, $@"{Classes}\.txt\OpenWithProgids", "Third.Text");
        Write(user, @"Software\RegisteredApplications", "Other", @"Software\Other\Capabilities");
        Write(user, @"Software\Oire\PlanCake", "Theme", "dark");
        Write(user, $@"{FileExtensions}\.cs\UserChoice", "ProgId", "Other.CSharp");
        var before = ListAll(user);

        // Twice, as after an update.
        foreach (var extension in new[] { ".cs", ".txt", ".cs" }) {
            registry.Register(extension, FileKindCatalog.OtherProgId, "An editor");
        }

        ListAll(user).Should().Contain(before);
        foreach (var extension in new[] { ".cs", ".txt", ".cs" }) {
            registry.Unregister(extension);
        }

        ListAll(user).Should().Equal(before);
    }

    // A later version may take a type the user typed for one of its kinds.
    [Fact]
    public void ATypeHasOneProgIdOfStilionsAtATime() {
        registry.Register(".foo", FileKindCatalog.OtherProgId, "An editor");

        registry.Register(".foo", CSharp, "Ein Editor");

        ListAll(user).Should().Equal(
            $@"{Classes}\.foo\OpenWithProgids|{CSharp}=",
            @"Software\Oire\Stilion\Capabilities|ApplicationDescription=Ein Editor",
            $@"Software\Oire\Stilion\Capabilities\FileAssociations|.foo={CSharp}",
            @"Software\RegisteredApplications|Stilion=Software\Oire\Stilion\Capabilities"
        );
    }

    [Fact]
    public void WhatWindowsRefusesToWriteLeavesNothingBehind() {
        Write(user, $@"{Classes}\.cs", value: "Other.CSharp");
        var before = ListAll(user);
        Deny($@"{Classes}\.cs");

        var register = () => registry.Register(".cs", CSharp, "An editor");

        register.Should().Throw<UnauthorizedAccessException>();
        ListAll(user).Should().Equal(before, "the list it began is gone again");
    }

    // Still listed, so that it's shown as registered, and that the uninstaller finds it.
    [Fact]
    public void WhatWindowsRefusesToDeleteStaysListed() {
        registry.Register(".cs", CSharp, "An editor");
        var before = ListAll(user);
        Deny($@"{Classes}\.cs\OpenWithProgids");

        var unregister = () => registry.Unregister(".cs");

        unregister.Should().Throw<SecurityException>();
        ListAll(user).Should().Equal(before);
    }

    // A backslash would name a key below another, and a ProgID of another program's isn't Stilion's to write.
    [Theory]
    [InlineData("cs", CSharp)]
    [InlineData(".", CSharp)]
    [InlineData(@".cs\shell", CSharp)]
    [InlineData(".cs", "Other.CSharp")]
    public void OnlyAnExtensionAndAProgIdOfStilionsAreWritten(string extension, string progId) {
        var register = () => registry.Register(extension, progId, "An editor");

        register.Should().Throw<ArgumentException>();
        ListAll(user).Should().BeEmpty();
    }

    /// <summary>Lets nobody write to a key, as another program may have it; it can still be read, and deleted at the end.</summary>
    private void Deny(string path) {
        using var identity = WindowsIdentity.GetCurrent();
        using var key = user.OpenSubKey(
            path,
            RegistryKeyPermissionCheck.ReadWriteSubTree,
            RegistryRights.ChangePermissions | RegistryRights.ReadKey
        )!;
        var security = key.GetAccessControl(AccessControlSections.Access);
        security.AddAccessRule(new RegistryAccessRule(
            identity.User!,
            RegistryRights.SetValue | RegistryRights.CreateSubKey,
            AccessControlType.Deny
        ));
        key.SetAccessControl(security);
    }

    // --- Reading ---

    [Fact]
    public void TheNewerFormOfTheUsersChoiceHolds() {
        Write(user, $@"{FileExtensions}\.cs\UserChoice", "ProgId", "Older");
        Write(user, $@"{FileExtensions}\.txt\UserChoice", "ProgId", "Older");
        Write(user, $@"{FileExtensions}\.cs\UserChoiceLatest\ProgId", "ProgId", "Newer");
        Write(user, $@"{FileExtensions}\.md\OpenWithProgids", "Listed");

        registry.ReadUserChoice(".cs").Should().Be("Newer");
        registry.ReadUserChoice(".txt").Should().Be("Older");
        registry.ReadUserChoice(".md").Should().BeNull();
        registry.ReadUserChoice(".log").Should().BeNull();
    }

    [Fact]
    public void TheProgramsOfATypeAreTheDefaultOneThenTheOthersWithoutThoseThatArentThere() {
        foreach (var progId in new[] { "User.Default", "User.Other", CSharp }) {
            Write(user, $@"{Classes}\{progId}");
        }

        foreach (var progId in new[] { "Machine.Default", "Machine.Other" }) {
            Write(machine, $@"{Classes}\{progId}");
        }

        Write(user, $@"{Classes}\.cs", value: "User.Default");
        Write(user, $@"{Classes}\.cs\OpenWithProgids", "User.Other");
        Write(user, $@"{Classes}\.cs\OpenWithProgids", CSharp);
        Write(user, $@"{Classes}\.cs\OpenWithProgids", "Uninstalled");
        Write(user, $@"{Classes}\.cs\OpenWithProgids", new string('x', 300));
        Write(machine, $@"{Classes}\.cs", value: "Machine.Default");
        Write(machine, $@"{Classes}\.cs\OpenWithProgids", "Machine.Other");
        Write(machine, $@"{Classes}\.cs\OpenWithProgids", "user.other");
        Write(machine, $@"{Classes}\.txt", value: "Uninstalled");

        var found = registry.ReadRegistered(".cs");
        found.Take(2).Should().Equal("User.Default", "Machine.Default");
        found.Skip(2).Should().BeEquivalentTo(CSharp, "User.Other", "Machine.Other");
        registry.ReadRegistered(".txt").Should().BeEmpty();
        registry.ReadRegistered(".md").Should().BeEmpty();
    }

    [Fact]
    public void TheCapabilitiesOfOtherProgramsAreReadWhateverIsWrongWithOne() {
        Write(user, $@"{Classes}\Other.CSharp");
        Write(machine, $@"{Classes}\Third.CSharp");
        foreach (var (under, name, place) in new[] {
            (user, "Other", @"Software\Other\Capabilities"),
            (user, "Gone", @"Software\Gone\Capabilities"),
            (user, "Blank", " "),
            (user, "Too long", new string('x', 300)),
            (machine, "Third", @"Software\Third\Capabilities"),
        }) {
            Write(under, @"Software\RegisteredApplications", name, place);
        }

        Write(user, @"Software\Other\Capabilities\FileAssociations", ".cs", "Other.CSharp");
        Write(user, @"Software\Other\Capabilities\FileAssociations", ".txt", "Uninstalled");
        Write(machine, @"Software\Third\Capabilities\FileAssociations", ".CS", "Third.CSharp");
        registry.Register(".cs", CSharp, "An editor");

        registry.ReadCapabilities().Should().ContainSingle()
            .Which.Value.Should().Equal("Other.CSharp", "Third.CSharp");
        registry.ReadCapabilities()[".Cs"].Should().HaveCount(2);
    }

    // --- Windows itself, on the real registry ---

    // The ProgIDs, the extension and the program are the test's: nothing of the user's has these names.
    [Fact]
    public void WindowsSaysWhatOpensATypeAndWhatTheProgramIsCalled() {
        var id = Guid.NewGuid().ToString("N")[..12];
        var extension = $".stiliontest{id}";
        string[] progIds = [$"Stilion.Tests.{id}.First", $"Stilion.Tests.{id}.Second"];
        WindowsAssociationRegistry windows = new();
        try {
            windows.ReadCurrentDefault(extension).Should().BeNull();
            windows.ReadProgramName(progIds[0]).Should().BeNull("there is no such ProgID yet");

            foreach (var progId in progIds) {
                Write(Registry.CurrentUser, $@"{Classes}\{progId}\shell\open\command", value: "\"C:\\None\\none.exe\" \"%1\"");
                Write(Registry.CurrentUser, $@"{Classes}\{progId}\shell\open", "FriendlyAppName", $"The program {progId}");
            }

            Write(Registry.CurrentUser, $@"{Classes}\{extension}\OpenWithProgids", progIds[0]);
            windows.ReadRegistered(extension).Should().Equal(progIds[0]);
            windows.ReadCurrentDefault(extension).Should().Be(progIds[0]);
            windows.ReadProgramName(progIds[0]).Should().Be($"The program {progIds[0]}");

            // With two, Windows would ask.
            Write(Registry.CurrentUser, $@"{Classes}\{extension}\OpenWithProgids", progIds[1]);
            windows.ReadCurrentDefault(extension).Should().BeNull();
            windows.ReadUserChoice(extension).Should().BeNull();
        } finally {
            foreach (var name in progIds.Append(extension)) {
                Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{name}", throwOnMissingSubKey: false);
            }

            // Windows notes each type it was asked about there.
            Registry.CurrentUser.DeleteSubKeyTree($@"{FileExtensions}\{extension}", throwOnMissingSubKey: false);
        }
    }
}
