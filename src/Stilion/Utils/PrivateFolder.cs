using System.Security.AccessControl;
using System.Security.Principal;

namespace Oire.Stilion.Utils;

/// <summary>Makes folders that no other user of the computer can read or write to, whatever the folder they're in allows.</summary>
internal static class PrivateFolder {
    /// <summary>
    /// Creates the folder <paramref name="path"/> for the user, the system and the computer's administrators
    /// alone. It mustn't be there yet: one made by someone else would keep their permissions.
    /// </summary>
    /// <exception cref="IOException">It's there already, or couldn't be created.</exception>
    /// <exception cref="UnauthorizedAccessException">It may not be created.</exception>
    public static void Create(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Path.Exists(path)) {
            throw new IOException($"{path} is there already.");
        }

        using var identity = WindowsIdentity.GetCurrent();
        DirectorySecurity security = new();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        SecurityIdentifier[] allowed = [
            identity.User ?? throw new UnauthorizedAccessException("The user has no identifier."),
            new(WellKnownSidType.LocalSystemSid, null),
            new(WellKnownSidType.BuiltinAdministratorsSid, null),
        ];
        foreach (var sid in allowed) {
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow
            ));
        }

        security.CreateDirectory(path);
    }
}
