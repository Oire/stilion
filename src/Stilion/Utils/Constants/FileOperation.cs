namespace Oire.Stilion.Utils.Constants;

/// <summary>
/// Flags and IDs of the shell's file operations (<c>IFileOperation</c>), from <c>ShObjIdl_core.h</c>
/// and <c>ShellAPI.h</c>.
/// </summary>
internal static class FileOperation {
    /// <summary>
    /// <c>FOF_NO_UI</c> (<c>ShellAPI.h</c>, <c>FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI |
    /// FOF_NOCONFIRMMKDIR</c>): no progress, question or error window at all.
    /// </summary>
    public const uint NoUi = 0x0004 | 0x0010 | 0x0400 | 0x0200;

    /// <summary>
    /// <c>FOF_ALLOWUNDO</c> (<c>ShellAPI.h</c>): the operation can be undone, which for a delete
    /// means the Recycle Bin.
    /// </summary>
    public const uint AllowUndo = 0x0040;

    /// <summary>
    /// <c>FOFX_RECYCLEONDELETE</c> (<c>ShObjIdl_core.h</c>, Windows 8 and later): a delete sends the
    /// item to the Recycle Bin rather than deleting it for good.
    /// </summary>
    public const uint RecycleOnDelete = 0x00080000;

    /// <summary>
    /// <c>TSF_DELETE_RECYCLE_IF_POSSIBLE</c> (<c>ShObjIdl_core.h</c>,
    /// <c>TRANSFER_SOURCE_FLAGS</c>): in <c>IFileOperationProgressSink::PreDeleteItem</c>, the item
    /// is about to go to the Recycle Bin; without it, it is about to be deleted for good.
    /// </summary>
    public const uint DeleteRecycleIfPossible = 0x80;

    /// <summary><c>CLSID_FileOperation</c> (<c>ShObjIdl_core.h</c>).</summary>
    public const string ClsidFileOperation = "3AD05575-8857-4850-9277-11B85BDB8E09";

    /// <summary><c>IID_IFileOperation</c> (<c>ShObjIdl_core.h</c>).</summary>
    public const string IidFileOperation = "947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8";

    /// <summary><c>IID_IFileOperationProgressSink</c> (<c>ShObjIdl_core.h</c>).</summary>
    public const string IidFileOperationProgressSink = "04B0F1A7-9490-44BC-96E1-4296A31252E2";

    /// <summary><c>IID_IShellItem</c> (<c>ShObjIdl_core.h</c>).</summary>
    public const string IidShellItem = "43826D1E-E718-42EE-BC55-A1E261C37BFE";
}
