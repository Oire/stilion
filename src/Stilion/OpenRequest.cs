namespace Oire.Stilion;

/// <summary>
/// One folder or file the command line asks to open: <c>stilion &lt;folder&gt;</c> or
/// <c>stilion &lt;file&gt;[:line[:column]]</c> (<see cref="StartupOptions.Resolve"/>).
/// </summary>
/// <param name="Kind">What it is: a folder, a file, a new file, or a path that can't be opened.</param>
/// <param name="Path">The full path, without the line and the column.</param>
/// <param name="Line">
/// The line asked for, counted from 1 as the file counts its lines, never display lines; null for none.
/// </param>
/// <param name="Column">The column asked for, counted from 1; null for none.</param>
internal sealed record OpenRequest(OpenRequestKind Kind, string Path, int? Line = null, int? Column = null);
