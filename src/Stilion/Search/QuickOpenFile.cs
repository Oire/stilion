using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Search;

/// <summary>A file Quick Open lists that isn't one of the open folder's, as its list gives them.</summary>
/// <param name="Workspace">
/// The workspace it's open through; null for a file of this computer opened recently, which finds its own.
/// </param>
/// <param name="Path">Its full path, in the workspace's own form.</param>
internal sealed record QuickOpenFile(IWorkspace? Workspace, string Path);
