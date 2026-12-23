namespace Oire.Stilion.Engine.Ignoring;

/// <summary>
/// The patterns of one source, a <c>.gitignore</c> file, <c>.git/info/exclude</c> or the exclude
/// settings, with the folder they're relative to.
/// </summary>
/// <param name="Folder">The folder the patterns are relative to, in the workspace's own path form.</param>
/// <param name="Patterns">The patterns, in the order of their lines: the last that matches decides.</param>
public sealed record IgnoreFile(string Folder, IReadOnlyList<IgnorePattern> Patterns);
