using System.Security.AccessControl;
using System.Security.Principal;

namespace Oire.Stilion.Tests;

/// <summary>
/// Keeps everyone, this user included, from reading or finding what is directly in a folder of the test's own, until it's
/// disposed: <see cref="File.Exists"/> then says false of the files that are there. The entries are those there when it's
/// made, each given the rule itself.
/// </summary>
internal sealed class DeniedFolder: IDisposable {
    private static readonly FileSystemAccessRule Rule = new(
        new SecurityIdentifier(WellKnownSidType.WorldSid, null),
        FileSystemRights.Read & ~FileSystemRights.ReadPermissions,
        AccessControlType.Deny
    );

    private readonly List<FileSystemInfo> denied = [];

    public DeniedFolder(string path) {
        DirectoryInfo folder = new(path);
        FileSystemInfo[] entries = [.. folder.EnumerateFileSystemInfos(), folder];
        try {
            foreach (var entry in entries) {
                // Taken back even when changing it fails halfway.
                denied.Add(entry);
                ChangeRule(entry, isDenied: true);
            }
        } catch {
            Dispose();
            throw;
        }
    }

    public void Dispose() {
        foreach (var entry in Enumerable.Reverse(denied)) {
            ChangeRule(entry, isDenied: false);
        }

        denied.Clear();
    }

    private static void ChangeRule(FileSystemInfo entry, bool isDenied) {
        FileSystemSecurity security = entry is DirectoryInfo folder
            ? folder.GetAccessControl(AccessControlSections.Access)
            : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);
        if (isDenied) {
            security.AddAccessRule(Rule);
        } else {
            security.RemoveAccessRule(Rule);
        }

        if (entry is DirectoryInfo changed) {
            changed.SetAccessControl((DirectorySecurity)security);
        } else {
            ((FileInfo)entry).SetAccessControl((FileSecurity)security);
        }
    }
}
