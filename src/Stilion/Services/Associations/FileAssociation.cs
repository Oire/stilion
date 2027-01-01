namespace Oire.Stilion.Services.Associations;

/// <summary>What Windows opens the files of one extension with, as it was when it was read.</summary>
/// <param name="Extension">The extension, with its dot.</param>
/// <param name="State">Who opens it, and whether the user chose that.</param>
/// <param name="IsRegistered">Whether Stilion is registered for it, so that Windows offers it or asks about it.</param>
/// <param name="Program">
/// The other program's name, as Windows shows it, in <see cref="AssociationState.OtherProgram"/> and
/// <see cref="AssociationState.ChosenOther"/>; null in the other states, and when Windows has no name for it.
/// </param>
internal sealed record FileAssociation(string Extension, AssociationState State, bool IsRegistered, string? Program) {
    /// <summary>Whether its box is checked: Stilion opens it or is registered for it, so also while Windows has still to ask.</summary>
    public bool IsChecked => IsRegistered || State is AssociationState.StilionAlone or AssociationState.ChosenStilion;

    /// <summary>Whether the user chose a program for it in Windows, Stilion or another: only Windows' settings change that.</summary>
    public bool IsChosen => State is AssociationState.ChosenStilion or AssociationState.ChosenOther;
}
