namespace Oire.Stilion.Services.Associations;

/// <summary>A kind of file the user can have Stilion open, such as C# (<see cref="FileKindCatalog"/>).</summary>
/// <param name="ProgId">
/// What Windows knows the kind by, such as <c>Oire.Stilion.CSharp</c>: a key under <c>Software\Classes</c> that the
/// installer makes, with the type's name File Explorer shows and the command that opens it.
/// </param>
/// <param name="Name">Its name in the interface language.</param>
/// <param name="Extensions">The extensions of its files, each with its dot and in lower case.</param>
internal sealed record FileKind(string ProgId, string Name, IReadOnlyList<string> Extensions);
