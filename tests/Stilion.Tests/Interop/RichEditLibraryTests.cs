using System.Runtime.InteropServices;
using AwesomeAssertions;
using Oire.Stilion.Interop;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Interop;

public sealed class RichEditLibraryTests {
    // wxWidgets frees it as its loop ends, while a screen reader may still hold an editor's text.
    [Fact]
    public void RichEditStaysLoadedHoweverOftenItIsFreed() {
        RichEditLibrary.KeepLoaded().Should().BeTrue();
        InteropMethods.GetModuleHandleEx(0, "msftedit.dll", out var library).Should().BeTrue();

        for (var times = 0; times < 20; times++) {
            NativeLibrary.Free(library);
        }

        InteropMethods.GetModuleHandleEx(0, "msftedit.dll", out _).Should().BeTrue("text controls use it to the end");
    }
}
