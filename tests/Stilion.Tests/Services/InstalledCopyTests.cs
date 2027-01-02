using AwesomeAssertions;
using Oire.Stilion.Services;

namespace Oire.Stilion.Tests.Services;

public sealed class InstalledCopyTests {
    private const string Folder = @"C:\Programs\Oire\Stilion\";

    public static TheoryData<string?, string?, int> Installations => new() {
        { @"C:\Programs\Oire\Stilion\", null, (int)InstallationScope.User },
        { @"c:\programs\oire\stilion", null, (int)InstallationScope.User },
        { null, @"C:\Programs\Oire\Stilion\", (int)InstallationScope.Everyone },
        { @"C:\Users\Ada\Programs\Oire\Stilion\", @"C:\Programs\Oire\Stilion", (int)InstallationScope.Everyone },
        { @"C:\Programs\Oire", @"C:\Programs\Oire\Stilion 2", (int)InstallationScope.None },
        { "", " ", (int)InstallationScope.None },
        { null, null, (int)InstallationScope.None },
    };

    [Theory]
    [MemberData(nameof(Installations))]
    public void ACopyIsInstalledOnlyWhereTheInstallerPutIt(string? userFolder, string? machineFolder, int expected) =>
        InstalledCopy.Find(Folder, userFolder, machineFolder).Should().Be((InstallationScope)expected);

    // The tests run from a build's folder, whether Stilion is installed on the computer or not.
    [Fact]
    public void ABuildIsntTheInstalledCopy() => InstalledCopy.Find().Should().Be(InstallationScope.None);
}
