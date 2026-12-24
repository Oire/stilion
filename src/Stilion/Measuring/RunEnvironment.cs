using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Oire.Stilion.Measuring;

/// <summary>The machine and the build a measurement runs on, which every measurements file says.</summary>
internal static class RunEnvironment {
    /// <summary>The processor's name, as Windows keeps it in the registry.</summary>
    public static string Processor {
        get {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "unknown";
        }
    }

    /// <summary>The Windows version, with its build number.</summary>
    public static string Windows => $"Windows {Environment.OSVersion.Version}";

    /// <summary>The .NET runtime.</summary>
    public static string Runtime => RuntimeInformation.FrameworkDescription;

    /// <summary>Whether the executable was published with Native AOT, rather than run under the JIT.</summary>
    public static bool IsNativeAot => !RuntimeFeature.IsDynamicCodeSupported;

    /// <summary>Whether it's a Debug build, whose numbers say nothing about the budgets.</summary>
#if DEBUG
    public static bool IsDebugBuild => true;
#else
    public static bool IsDebugBuild => false;
#endif
}
