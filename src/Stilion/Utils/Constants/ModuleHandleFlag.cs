namespace Oire.Stilion.Utils.Constants;

/// <summary>What <c>GetModuleHandleEx</c> does with the library it finds.</summary>
internal static class ModuleHandleFlag {
    /// <summary>
    /// <c>GET_MODULE_HANDLE_EX_FLAG_PIN</c> (<c>libloaderapi.h</c>): the library stays loaded until the process
    /// ends, however many times it's freed.
    /// </summary>
    public const uint Pin = 0x00000001;
}
