namespace Oire.Stilion.Services.Associations;

/// <summary>What became of the changes <see cref="AssociationService.Apply"/> was asked for: each extension is in one of the lists.</summary>
/// <param name="Done">Those that are now as asked.</param>
/// <param name="LeftToWindows">Those left alone, since the user chose a program for them in Windows.</param>
/// <param name="Failed">Those that couldn't be changed; the log says why.</param>
internal sealed record AssociationChanges(
    IReadOnlyList<string> Done,
    IReadOnlyList<string> LeftToWindows,
    IReadOnlyList<string> Failed
);
