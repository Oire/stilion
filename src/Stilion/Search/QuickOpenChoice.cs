namespace Oire.Stilion.Search;

/// <summary>What the user chose in Quick Open.</summary>
/// <param name="File">The file, its path a full one; null for the document that was current.</param>
/// <param name="Line">The line to go to, counted from 1; null to stay where the file is.</param>
/// <param name="Column">The column, counted from 1; null for the line's start.</param>
internal sealed record QuickOpenChoice(QuickOpenFile? File, int? Line, int? Column);
