namespace Oire.Stilion.Utils.Constants;

/// <summary>A process's standard streams, and the console they may lead to, as the console functions name them.</summary>
internal static class StandardStream {
    /// <summary><c>STD_OUTPUT_HANDLE</c> (<c>WinBase.h</c>).</summary>
    public const int Output = -11;

    /// <summary><c>STD_ERROR_HANDLE</c> (<c>WinBase.h</c>).</summary>
    public const int Error = -12;

    /// <summary><c>FILE_TYPE_UNKNOWN</c> (<c>WinBase.h</c>): the handle leads nowhere.</summary>
    public const uint Nowhere = 0x0;

    /// <summary><c>ATTACH_PARENT_PROCESS</c> (<c>WinCon.h</c>): the console of the process that started this one.</summary>
    public const uint ParentConsole = UInt32.MaxValue;

    /// <summary>The file name that opens the attached console's screen for writing.</summary>
    public const string ConsoleScreen = "CONOUT$";
}
