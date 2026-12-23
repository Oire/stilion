namespace Oire.Stilion.Tests.Installer;

/// <summary>A command line that a shell ran to its end.</summary>
/// <param name="ExitCode">The shell's exit code.</param>
/// <param name="Output">What it printed, complete once every program that can still write there has exited.</param>
/// <param name="Errors">The same for its error output.</param>
internal sealed record CommandRun(int ExitCode, Task<string> Output, Task<string> Errors);
