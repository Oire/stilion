namespace Oire.Punctum.Engine.Tests.Workspaces;

/// <summary>
/// Whether a test can create symbolic links here. Linux always lets it; Windows does with Developer
/// Mode on or administrator rights.
/// </summary>
internal static class LinkSupport {
    /// <summary>
    /// <c>ERROR_PRIVILEGE_NOT_HELD</c> (winerror.h) as an <c>HRESULT</c>: Windows refuses the link to
    /// this user.
    /// </summary>
    private const int PrivilegeNotHeld = unchecked((int)0x80070522);

    /// <summary>
    /// Skips the test when Windows refuses links to this user, found by creating one in
    /// <paramref name="folder"/> and deleting it. Any other failure fails the test.
    /// </summary>
    public static void SkipUnlessAvailable(string folder) {
        var probe = Path.Combine(folder, "link-probe");
        try {
            File.CreateSymbolicLink(probe, Path.Combine(folder, "link-probe-target"));
        } catch (IOException exception) when (OperatingSystem.IsWindows() && exception.HResult == PrivilegeNotHeld) {
            Assert.Skip("Windows lets this user create links only with Developer Mode on or as administrator.");
        }

        File.Delete(probe);
    }
}
