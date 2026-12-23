namespace Oire.Stilion.Tests.Installer;

/// <summary>What <see cref="StubProgram"/> recorded as it started.</summary>
/// <param name="ProcessId">The program's process.</param>
/// <param name="CurrentFolder">Its current folder.</param>
/// <param name="Arguments">Its arguments, as Windows programs read them.</param>
internal sealed record StubStart(int ProcessId, string CurrentFolder, IReadOnlyList<string> Arguments);
