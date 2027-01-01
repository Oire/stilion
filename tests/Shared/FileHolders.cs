using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Oire.Stilion.Tests.Shared;

/// <summary>Finds which programs have a file open, through Windows' Restart Manager, as an installer does.</summary>
[SupportedOSPlatform("windows")]
internal static partial class FileHolders {
    /// <summary><c>CCH_RM_SESSION_KEY</c> (<c>RestartManager.h</c>) and the end of the string.</summary>
    private const int SessionKeyLength = 33;

    /// <summary>
    /// The size of an <c>RM_PROCESS_INFO</c> (<c>RestartManager.h</c>), which begins with the process's id: the id and its
    /// start time, two names of 256 and 64 characters, and four 32-bit values.
    /// </summary>
    private const int ProcessInfoSize = 12 + (2 * 256) + (2 * 64) + (4 * 4);

    /// <summary>The most processes asked for; a file the tests made has one, or two.</summary>
    private const int MaximumCount = 16;

    /// <summary>The ids of the processes that have <paramref name="file"/> open; none when Windows can't say.</summary>
    public static IReadOnlyList<int> Find(string file) {
        if (RmStartSession(out var session, 0, new char[SessionKeyLength]) != 0) {
            return [];
        }

        try {
            var infos = new byte[ProcessInfoSize * MaximumCount];
            var count = (uint)MaximumCount;
            if (RmRegisterResources(session, 1, [file], 0, 0, 0, 0) != 0
                || RmGetList(session, out _, ref count, infos, out _) != 0) {
                return [];
            }

            return [.. Enumerable.Range(0, (int)count).Select(index => BitConverter.ToInt32(infos, index * ProcessInfoSize))];
        } finally {
            _ = RmEndSession(session);
        }
    }

    /// <summary><c>RmStartSession</c> (<c>RestartManager.h</c>).</summary>
    [LibraryImport("rstrtmgr.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int RmStartSession(out uint session, uint flags, [Out] char[] sessionKey);

    /// <summary><c>RmRegisterResources</c> (<c>RestartManager.h</c>).</summary>
    [LibraryImport("rstrtmgr.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int RmRegisterResources(
        uint session,
        uint fileCount,
        string[] files,
        uint applicationCount,
        nint applications,
        uint serviceCount,
        nint services
    );

    /// <summary><c>RmGetList</c> (<c>RestartManager.h</c>).</summary>
    [LibraryImport("rstrtmgr.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int RmGetList(
        uint session,
        out uint countNeeded,
        ref uint count,
        [Out] byte[] processInfos,
        out uint rebootReasons
    );

    /// <summary><c>RmEndSession</c> (<c>RestartManager.h</c>).</summary>
    [LibraryImport("rstrtmgr.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int RmEndSession(uint session);
}
