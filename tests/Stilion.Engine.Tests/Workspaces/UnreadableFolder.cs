using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>
/// Keeps this user from listing a folder until it's disposed, so that the test's folder can be deleted. A test that
/// uses it skips on Linux as root, who may read every folder.
/// </summary>
internal sealed class UnreadableFolder: IDisposable {
    private readonly string path;
    private readonly UnixFileMode mode;

    public UnreadableFolder(string path) {
        this.path = path;
        if (OperatingSystem.IsWindows()) {
            ChangeRule(isDenied: true);
        } else {
            Assert.SkipWhen(Environment.IsPrivilegedProcess, "Root may read every folder.");
            mode = File.GetUnixFileMode(path);
            File.SetUnixFileMode(path, UnixFileMode.None);
        }
    }

    public void Dispose() {
        if (OperatingSystem.IsWindows()) {
            ChangeRule(isDenied: false);
        } else {
            File.SetUnixFileMode(path, mode);
        }
    }

    [SupportedOSPlatform("windows")]
    private void ChangeRule(bool isDenied) {
        DirectoryInfo folder = new(path);
        var security = folder.GetAccessControl();
        FileSystemAccessRule rule = new(
            new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.ListDirectory,
            AccessControlType.Deny
        );
        if (isDenied) {
            security.AddAccessRule(rule);
        } else {
            security.RemoveAccessRule(rule);
        }

        folder.SetAccessControl(security);
    }
}
