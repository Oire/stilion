namespace Oire.Stilion.Services.Associations;

/// <summary>
/// What Windows knows of the programs that open each type of file, read for everyone and for the user, and what Stilion
/// registers, for the user alone. An extension has its dot.
/// </summary>
/// <remarks>
/// A method that reads or writes throws <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/> or
/// <see cref="System.Security.SecurityException"/> when Windows refuses.
/// </remarks>
internal interface IAssociationRegistry {
    /// <summary>The ProgID of the program the user chose in Windows for the type; null when they chose none.</summary>
    string? ReadUserChoice(string extension);

    /// <summary>The ProgID Windows says it opens the type with; null when it says none, as when it would ask.</summary>
    string? ReadCurrentDefault(string extension);

    /// <summary>
    /// The ProgIDs registered for the type under its own key, Stilion's too, the default one first. Those that don't
    /// exist, which Windows ignores, are left out.
    /// </summary>
    IReadOnlyList<string> ReadRegistered(string extension);

    /// <summary>The ProgIDs that other programs' <c>Capabilities</c> name for each extension, without those that don't exist.</summary>
    IReadOnlyDictionary<string, IReadOnlyList<string>> ReadCapabilities();

    /// <summary>Stilion's own list, its <c>Capabilities</c>: each extension it registered, with the ProgID it did so under.</summary>
    IReadOnlyDictionary<string, string> ReadOwnList();

    /// <summary>The name of the program a ProgID opens files with, as Windows shows it; null when it has none.</summary>
    string? ReadProgramName(string progId);

    /// <summary>
    /// Adds <paramref name="progId"/> to the programs registered for the type, and the type to Stilion's list, which
    /// Windows' settings show with <paramref name="description"/>. The default program isn't written. When Windows
    /// refuses any of it, what was written is taken away again.
    /// </summary>
    void Register(string extension, string progId, string description);

    /// <summary>
    /// Takes away what <see cref="Register"/> added for the type, with Stilion's list once it's empty: values of
    /// Stilion's alone, and a key only when nothing is left in it.
    /// </summary>
    void Unregister(string extension);

    /// <summary>Has File Explorer read again which programs open which files.</summary>
    void TellShell();
}
