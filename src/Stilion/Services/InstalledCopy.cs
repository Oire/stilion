using System.Security;
using Microsoft.Win32;
using Serilog;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Services;

/// <summary>
/// Whether the running copy is the one the installer put there, for this user or for everyone, by where Inno Setup says
/// that it installed Stilion. Any other copy, such as a build, is none.
/// </summary>
internal static class InstalledCopy {
    /// <summary>Who the running copy is installed for.</summary>
    public static InstallationScope Find() =>
        Find(AppContext.BaseDirectory, ReadFolder(Registry.CurrentUser), ReadFolder(Registry.LocalMachine));

    /// <summary>Who the copy in <paramref name="folder"/> is installed for.</summary>
    /// <param name="folder">The copy's folder.</param>
    /// <param name="userFolder">Where Stilion was installed for this user alone; null when it wasn't.</param>
    /// <param name="machineFolder">Where it was installed for everyone; null when it wasn't.</param>
    internal static InstallationScope Find(string folder, string? userFolder, string? machineFolder) {
        ArgumentNullException.ThrowIfNull(folder);

        if (IsSame(folder, userFolder)) {
            return InstallationScope.User;
        }

        return IsSame(folder, machineFolder) ? InstallationScope.Everyone : InstallationScope.None;
    }

    private static bool IsSame(string folder, string? installed) =>
        !String.IsNullOrWhiteSpace(installed)
            && String.Equals(
                Path.TrimEndingDirectorySeparator(folder),
                Path.TrimEndingDirectorySeparator(installed),
                StringComparison.OrdinalIgnoreCase
            );

    /// <summary>Where Stilion was installed, as Inno Setup wrote it under <paramref name="root"/>; null when it wasn't.</summary>
    private static string? ReadFolder(RegistryKey root) {
        try {
            using var key = root.OpenSubKey(
                $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{App.InstallerId}_is1"
            );
            return key?.GetValue("InstallLocation") as string;
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) {
            Log.ForContext(typeof(InstalledCopy)).Warning(error, "Couldn't read where Stilion is installed");
            return null;
        }
    }
}
