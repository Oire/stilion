namespace Oire.Stilion.Utils.Constants;

/// <summary>What <c>GetHandleInformation</c> says of a handle, from <c>WinBase.h</c>.</summary>
internal static class HandleFlag {
    /// <summary>
    /// <c>HANDLE_FLAG_INHERIT</c> (<c>WinBase.h</c>): programs this one starts can get the handle, or this one got
    /// it from the program that started it.
    /// </summary>
    public const uint Inherit = 0x1;
}
