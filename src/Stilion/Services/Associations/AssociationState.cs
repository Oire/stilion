namespace Oire.Stilion.Services.Associations;

/// <summary>What Windows opens a type of file with, as far as Stilion is concerned.</summary>
internal enum AssociationState {
    /// <summary>No program is registered for it: Stilion opens it once it's registered.</summary>
    NoProgram,

    /// <summary>Stilion opens it, the only program registered for it.</summary>
    StilionAlone,

    /// <summary>Stilion opens it, since the user chose it in Windows, which alone can change that.</summary>
    ChosenStilion,

    /// <summary>
    /// Another program is registered for it, but the user chose none. With Stilion registered too, Windows asks at the
    /// next such file.
    /// </summary>
    OtherProgram,

    /// <summary>The user chose another program for it in Windows, which alone can change that.</summary>
    ChosenOther,
}
