using System.Diagnostics;
using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>Runs the ripgrep the repository pins.</summary>
internal static class TestRipgrep {
    /// <summary>
    /// Its path, where the script puts it, never another copy's (<c>STILION_RG</c>, <c>PATH</c>). A test that needs it
    /// fails without it, and never skips.
    /// </summary>
    public static string Path =>
        new RipgrepLocator(null, AppContext.BaseDirectory, static _ => null).Locate().Path
        ?? throw new InvalidOperationException("This test needs ripgrep: run ./scripts/Get-Ripgrep.ps1 once.");

    /// <summary>Runs it in <paramref name="folder"/>, and gives what it wrote to its standard output.</summary>
    public static async Task<byte[]> RunAsync(string folder, IEnumerable<string> arguments, CancellationToken token) {
        using var process = Process.Start(new ProcessStartInfo(Path, arguments) {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        })!;
        using MemoryStream output = new();
        await process.StandardOutput.BaseStream.CopyToAsync(output, token);
        await process.WaitForExitAsync(token);
        return output.ToArray();
    }
}
