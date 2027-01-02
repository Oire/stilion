using Oire.Stilion.Services.Associations;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>What became of it when the user checked or unchecked an item of the <see cref="AssociationTree"/>.</summary>
/// <param name="IsAsking">Whether types were checked that Windows will ask about, since another program is registered too.</param>
/// <param name="Left">The types that stayed as they were, since the user chose a program for them in Windows.</param>
internal sealed record AssociationToggle(bool IsAsking, IReadOnlyList<FileAssociation> Left);
