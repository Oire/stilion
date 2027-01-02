namespace Oire.Stilion.Utils.Constants;

/// <summary>What Stilion tells the shell has changed (<c>SHChangeNotify</c>), from <c>ShlObj_core.h</c>.</summary>
internal static class ShellChange {
    /// <summary><c>SHCNE_ASSOCCHANGED</c> (<c>ShlObj_core.h</c>): which programs open which files.</summary>
    public const int AssociationsChanged = 0x08000000;

    /// <summary><c>SHCNF_IDLIST</c> (<c>ShlObj_core.h</c>): the items are ID lists, or none.</summary>
    public const uint ItemIdList = 0;
}
