namespace Oire.Stilion.Engine.Workspaces;

/// <summary>Where a workspace's folders and files are.</summary>
public enum WorkspaceKind {
    /// <summary>On this machine (<see cref="LocalWorkspace"/>).</summary>
    Local,

    /// <summary>In a WSL distribution, through the Agent (Phase 5).</summary>
    Wsl,

    /// <summary>On a machine reached over SSH, through the Agent (Phase 6).</summary>
    Ssh,
}
