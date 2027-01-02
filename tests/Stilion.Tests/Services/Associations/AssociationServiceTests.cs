using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Services.Associations;

/// <summary>What <see cref="AssociationService"/> makes of Windows' associations, and what it changes, on a registry of the test's own.</summary>
public sealed class AssociationServiceTests {
    private const string CSharp = $"{App.ProgIdPrefix}CSharp";
    private const string Notepad = "txtfile";

    private readonly FakeAssociationRegistry registry = new();
    private readonly AssociationService service;

    public AssociationServiceTests() {
        service = new AssociationService(registry, InstallationScope.User);
        registry.Names[Notepad] = "Notepad";
        registry.Names["Other.CSharp"] = "Visual Studio";
    }

    private FileAssociation Read(string extension) => service.Read([extension]).Should().ContainSingle().Subject;

    // --- The five states ---

    [Fact]
    public void ATypeNobodyRegisteredHasNoProgram() {
        var association = Read(".cs");

        association.Should().Be(new FileAssociation(".cs", AssociationState.NoProgram, false, null));
        association.IsChecked.Should().BeFalse();
        association.IsChosen.Should().BeFalse();
    }

    [Fact]
    public void StilionOpensATypeItAloneIsRegisteredFor() {
        service.Apply([".cs"], []);

        var association = Read(".cs");

        association.Should().Be(new FileAssociation(".cs", AssociationState.StilionAlone, true, null));
        association.IsChecked.Should().BeTrue();
        association.IsChosen.Should().BeFalse();
    }

    // What "Open with, Always" writes counts as Stilion too, though Stilion registered nothing.
    [Theory]
    [InlineData(CSharp)]
    [InlineData("oire.stilion.csharp")]
    [InlineData(@"Applications\stilion.exe")]
    [InlineData(@"Applications\STILION.EXE")]
    public void ATypeTheUserGaveStilionInWindowsIsStilionsByChoice(string choice) {
        registry.Choices[".cs"] = choice;
        registry.Registered[".cs"] = ["Other.CSharp"];

        var association = Read(".cs");

        association.Should().Be(new FileAssociation(".cs", AssociationState.ChosenStilion, false, null));
        association.IsChecked.Should().BeTrue();
        association.IsChosen.Should().BeTrue();
    }

    [Fact]
    public void AnotherProgramIsNamedWhenTheUserDidntChooseIt() {
        registry.Registered[".cs"] = ["Other.CSharp"];

        var association = Read(".cs");

        association.Should().Be(new FileAssociation(".cs", AssociationState.OtherProgram, false, "Visual Studio"));
        association.IsChecked.Should().BeFalse();
        association.IsChosen.Should().BeFalse();
    }

    // Windows has still to ask, and the other program's name says why.
    [Fact]
    public void WithAnotherProgramBesideItATypeOfStilionsIsCheckedAndNotYetItsOwn() {
        registry.Registered[".cs"] = ["Other.CSharp"];
        service.Apply([".cs"], []);

        var association = Read(".cs");

        association.Should().Be(new FileAssociation(".cs", AssociationState.OtherProgram, true, "Visual Studio"));
        association.IsChecked.Should().BeTrue();
    }

    [Fact]
    public void AProgramTheUserChoseIsNamedAndNotAsked() {
        registry.Choices[".txt"] = Notepad;
        registry.Registered[".txt"] = ["Other.CSharp"];

        var association = Read(".txt");

        association.Should().Be(new FileAssociation(".txt", AssociationState.ChosenOther, false, "Notepad"));
        association.IsChecked.Should().BeFalse();
        association.IsChosen.Should().BeTrue();
    }

    // Windows asked, and the user chose the other program: Stilion is still registered, but doesn't open the type.
    [Fact]
    public void AProgramChosenAfterStilionWasRegisteredLeavesTheTypeUnchecked() {
        service.Apply([".txt"], []);
        registry.Choices[".txt"] = Notepad;

        var association = Read(".txt");

        association.Should().Be(new FileAssociation(".txt", AssociationState.ChosenOther, true, "Notepad"));
        association.IsChecked.Should().BeFalse();
    }

    // A program that looks like Stilion by its name alone is another.
    [Theory]
    [InlineData("Oire.StilionTools.File")]
    [InlineData(@"Applications\mystilion.exe")]
    public void AProgramWithASimilarNameIsAnother(string choice) {
        registry.Choices[".cs"] = choice;

        Read(".cs").State.Should().Be(AssociationState.ChosenOther);
    }

    // Capabilities alone make Windows ask, so such a type isn't free.
    [Fact]
    public void AProgramThatOnlyItsCapabilitiesNameIsAnotherToo() {
        registry.Capabilities[".cs"] = ["Other.CSharp"];

        Read(".cs").Should().Be(new FileAssociation(".cs", AssociationState.OtherProgram, false, "Visual Studio"));
    }

    [Fact]
    public void OfSeveralProgramsTheOneThatOpensTheTypeIsNamed() {
        registry.Registered[".txt"] = ["Other.CSharp", "Nameless"];
        registry.Defaults[".txt"] = Notepad;

        Read(".txt").Program.Should().Be("Notepad");
    }

    [Fact]
    public void AProgramWithoutANameIsPassedOverForOneWithAName() {
        registry.Registered[".txt"] = ["Nameless", Notepad];
        registry.Registered[".log"] = ["Nameless"];

        service.Read([".txt", ".log"]).Select(association => (association.State, association.Program)).Should().Equal(
            (AssociationState.OtherProgram, "Notepad"),
            (AssociationState.OtherProgram, null)
        );
    }

    // A copy that was stopped between its two writes: Windows asks all the same, and unchecking takes it away.
    [Fact]
    public void ATypeThatIsOnlyInStilionsListIsRegistered() {
        registry.OwnList[".cs"] = CSharp;

        Read(".cs").Should().Be(new FileAssociation(".cs", AssociationState.StilionAlone, true, null));
    }

    // It must not look free: nothing is known of it.
    [Fact]
    public void ATypeThatCantBeReadIsTakenForAnotherProgramsAndTheOthersAreRead() {
        registry.Unreadable.Add(".cs");

        service.Read([".cs", ".txt"]).Select(association => association.State)
            .Should().Equal(AssociationState.OtherProgram, AssociationState.NoProgram);
    }

    // --- Changing them ---

    [Fact]
    public void EachTypeIsRegisteredUnderItsKindAndTheShellIsToldOnce() {
        var changes = service.Apply([".cs", ".txt", ".foo"], []);

        changes.Done.Should().Equal(".cs", ".txt", ".foo");
        changes.LeftToWindows.Should().BeEmpty();
        changes.Failed.Should().BeEmpty();
        registry.Writes.Should().Equal("+.cs CSharp", "+.txt PlainText", "+.foo OtherExtensions", "told");
        registry.Description.Should().Be("A light, fast, accessible code editor.");
    }

    [Fact]
    public void TakingATypeAwayLeavesTheOtherPrograms() {
        registry.Registered[".cs"] = ["Other.CSharp"];
        service.Apply([".cs", ".txt"], []);
        registry.Writes.Clear();

        service.Apply([], [".cs"]).Done.Should().Equal(".cs");

        registry.Writes.Should().Equal("-.cs", "told");
        registry.Registered[".cs"].Should().Equal("Other.CSharp");
        service.Read([".cs", ".txt"]).Select(association => association.IsChecked).Should().Equal(false, true);
    }

    // They may have chosen since the page read it, so the choice is read again before each change.
    [Fact]
    public void ATypeTheUserChoseAProgramForIsLeftToWindows() {
        service.Apply([".cs"], []);
        registry.Writes.Clear();
        registry.Choices[".txt"] = Notepad;
        registry.Choices[".cs"] = CSharp;

        var changes = service.Apply([".txt"], [".cs"]);

        changes.Done.Should().BeEmpty();
        changes.LeftToWindows.Should().Equal(".txt", ".cs");
        registry.Writes.Should().BeEmpty("with nothing written, there's nothing to tell the shell");
    }

    [Fact]
    public void ATypeTheUserGaveStilionInWindowsNeedsNoRegistration() {
        registry.Choices[".cs"] = CSharp;

        service.Apply([".cs"], []).Done.Should().Equal(".cs");

        registry.Writes.Should().BeEmpty();
    }

    // Windows asked, and the user chose the other program: what Stilion registered can still go.
    [Fact]
    public void WhatStilionRegisteredGoesAlsoOnceTheUserChoseAnotherProgram() {
        service.Apply([".txt"], []);
        registry.Choices[".txt"] = Notepad;
        registry.Writes.Clear();

        service.Apply([], [".txt"]).Done.Should().Equal(".txt");

        registry.Writes.Should().Equal("-.txt", "told");
    }

    [Fact]
    public void WhatWindowsRefusesIsReportedAndTheOthersGoOn() {
        service.Apply([".log"], []);
        registry.Writes.Clear();
        registry.Unwritable.UnionWith([".cs", ".log"]);
        registry.Unreadable.Add(".md");

        var changes = service.Apply([".cs", ".md", ".txt"], [".log"]);

        changes.Failed.Should().Equal(".cs", ".md", ".log");
        changes.Done.Should().Equal(".txt");
        registry.Writes.Should().Equal("+.txt PlainText", "told");
    }

    [Fact]
    public void ACopyInstalledForEveryoneChangesTheUsersAssociations() {
        AssociationService copy = new(registry, InstallationScope.Everyone);

        copy.CanChange.Should().BeTrue();
        copy.Apply([".cs"], []).Done.Should().Equal(".cs");
    }

    [Fact]
    public void ACopyThatIsntInstalledReadsAndChangesNothing() {
        registry.Registered[".cs"] = ["Other.CSharp"];
        registry.Registered[".txt"] = [FileKindCatalog.OtherProgId];
        AssociationService copy = new(registry, InstallationScope.None);

        var changes = copy.Apply([".cs"], [".txt"]);

        copy.CanChange.Should().BeFalse();
        changes.Should().BeEquivalentTo(new AssociationChanges([], [], [".cs", ".txt"]));
        registry.Writes.Should().BeEmpty();
        copy.Read([".cs", ".txt"]).Select(association => association.State)
            .Should().Equal(AssociationState.OtherProgram, AssociationState.StilionAlone);
    }

    // The field shows them again, whatever ProgID an older version gave them.
    [Fact]
    public void TheOtherExtensionsAreThoseOfStilionsListThatNoKindHas() {
        service.Apply([".zzz", ".cs", ".foo"], []);
        registry.OwnList[".txt"] = FileKindCatalog.OtherProgId;
        registry.OwnList[".old"] = CSharp;

        service.ReadOtherExtensions().Should().Equal(".foo", ".old", ".zzz");
    }

    // --- Windows' settings ---

    [Theory]
    [InlineData(26100, true, "ms-settings:defaultapps?registeredAppUser=Stilion")]
    [InlineData(22000, true, "ms-settings:defaultapps?registeredAppUser=Stilion")]
    [InlineData(22000, false, "ms-settings:defaultapps")]
    [InlineData(19045, true, "ms-settings:defaultapps")]
    public void WindowsSettingsHaveAPageForStilionOnceItIsRegistered(int build, bool isRegistered, string address) {
        if (isRegistered) {
            service.Apply([".cs"], []);
        }

        service.GetSettingsAddress([], build).Should().Be(address);
    }

    [Theory]
    [InlineData(true, ".cs")]
    [InlineData(true, ".CS", ".foo")]
    [InlineData(false, ".txt")]
    [InlineData(false, ".cs", ".txt")]
    public void StilionsPageIsOpenedOnlyWhenItHasEveryTypeWanted(bool isOwn, params string[] extensions) {
        service.Apply([".cs", ".foo"], []);

        service.GetSettingsAddress(extensions, 26100).Should().Be(
            isOwn ? "ms-settings:defaultapps?registeredAppUser=Stilion" : "ms-settings:defaultapps"
        );
    }
}
