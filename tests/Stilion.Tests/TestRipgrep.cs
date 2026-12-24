using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Tests;

/// <summary>
/// The ripgrep the repository pins, where <c>scripts/Get-Ripgrep.ps1</c> puts it, never another copy of this computer's
/// (<c>STILION_RG</c>, <c>PATH</c>). A test that needs it fails without it, naming that script, and never skips.
/// </summary>
internal static class TestRipgrep {
    /// <summary>What finds it, or nothing: for a window whose test may never search.</summary>
    public static RipgrepLocator Locator { get; } = new(null, AppContext.BaseDirectory, static _ => null);

    /// <summary>Its path, for a test that needs it.</summary>
    public static string Path => Locator.Locate().Path
        ?? throw new InvalidOperationException("This test needs ripgrep: run ./scripts/Get-Ripgrep.ps1 once.");

    /// <summary><see cref="Locator"/>, for a test that needs it.</summary>
    public static RipgrepLocator Require() {
        _ = Path;
        return Locator;
    }
}
