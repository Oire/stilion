using AwesomeAssertions;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Tests.Accessibility;

/// <summary>Checks what MSAA says of a control, as JAWS and NVDA read it (<see cref="MsaaReader"/>).</summary>
internal static class MsaaChecker {
    /// <summary>Checks <paramref name="control"/>'s MSAA role and name.</summary>
    public static void ShouldBe(Window control, int role, string name) {
        var msaa = MsaaReader.Read(control.NativeHandle, ObjectId.Client);
        msaa.Role.Should().Be(role, name);
        msaa.Name.Should().Be(name);
    }
}
