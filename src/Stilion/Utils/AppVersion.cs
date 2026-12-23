using System.Reflection;

namespace Oire.Stilion.Utils;

/// <summary>The version GitVersion gave the build, such as 1.0.0.250.</summary>
internal static class AppVersion {
    /// <summary>
    /// The informational version, without build metadata after a "+", or the assembly's when there's none.
    /// </summary>
    public static string Current { get; } = Read(typeof(AppVersion).Assembly);

    private static string Read(Assembly assembly) {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (String.IsNullOrWhiteSpace(informational)) {
            return assembly.GetName().Version?.ToString() ?? String.Empty;
        }

        var metadata = informational.IndexOf('+', StringComparison.Ordinal);
        return metadata >= 0 ? informational[..metadata] : informational;
    }
}
