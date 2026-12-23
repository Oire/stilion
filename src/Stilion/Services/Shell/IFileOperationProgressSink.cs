using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Services.Shell;

/// <summary>
/// The shell's <c>IFileOperationProgressSink</c> (<c>ShObjIdl_core.h</c>): what an
/// <see cref="IFileOperation"/> tells as it works, and where a <c>Pre…</c> method can stop it.
/// </summary>
/// <remarks>
/// Implemented by Stilion, not called: every method of the header is here in its exact place, as
/// on <see cref="IFileOperation"/>, each with its vtable slot, counting <c>IUnknown</c>'s three.
/// Shell items and strings come as raw pointers, which the sink doesn't keep. Each method returns
/// an <c>HRESULT</c>; a failure from a <c>Pre…</c> method stops the operation.
/// </remarks>
[GeneratedComInterface]
[Guid(FileOperation.IidFileOperationProgressSink)]
internal partial interface IFileOperationProgressSink {
    /// <summary>Slot 3, <c>StartOperations</c>.</summary>
    [PreserveSig]
    int StartOperations();

    /// <summary>Slot 4, <c>FinishOperations</c>.</summary>
    [PreserveSig]
    int FinishOperations(int result);

    /// <summary>Slot 5, <c>PreRenameItem</c>.</summary>
    [PreserveSig]
    int PreRenameItem(uint flags, nint item, nint newName);

    /// <summary>Slot 6, <c>PostRenameItem</c>.</summary>
    [PreserveSig]
    int PostRenameItem(uint flags, nint item, nint newName, int renameResult, nint newlyCreated);

    /// <summary>Slot 7, <c>PreMoveItem</c>.</summary>
    [PreserveSig]
    int PreMoveItem(uint flags, nint item, nint destinationFolder, nint newName);

    /// <summary>Slot 8, <c>PostMoveItem</c>.</summary>
    [PreserveSig]
    int PostMoveItem(uint flags, nint item, nint destinationFolder, nint newName, int moveResult, nint newlyCreated);

    /// <summary>Slot 9, <c>PreCopyItem</c>.</summary>
    [PreserveSig]
    int PreCopyItem(uint flags, nint item, nint destinationFolder, nint newName);

    /// <summary>Slot 10, <c>PostCopyItem</c>.</summary>
    [PreserveSig]
    int PostCopyItem(uint flags, nint item, nint destinationFolder, nint newName, int copyResult, nint newlyCreated);

    /// <summary>
    /// Slot 11, <c>PreDeleteItem</c>: <paramref name="flags"/> holds
    /// <see cref="FileOperation.DeleteRecycleIfPossible"/> when the item is about to go to the
    /// Recycle Bin.
    /// </summary>
    [PreserveSig]
    int PreDeleteItem(uint flags, nint item);

    /// <summary>
    /// Slot 12, <c>PostDeleteItem</c>: <paramref name="newlyCreated"/> is the item in the Recycle
    /// Bin, or 0 when it was deleted for good.
    /// </summary>
    [PreserveSig]
    int PostDeleteItem(uint flags, nint item, int deleteResult, nint newlyCreated);

    /// <summary>Slot 13, <c>PreNewItem</c>.</summary>
    [PreserveSig]
    int PreNewItem(uint flags, nint destinationFolder, nint newName);

    /// <summary>Slot 14, <c>PostNewItem</c>.</summary>
    [PreserveSig]
    int PostNewItem(
        uint flags,
        nint destinationFolder,
        nint newName,
        nint templateName,
        uint fileAttributes,
        int newResult,
        nint newItem
    );

    /// <summary>Slot 15, <c>UpdateProgress</c>.</summary>
    [PreserveSig]
    int UpdateProgress(uint workTotal, uint workSoFar);

    /// <summary>Slot 16, <c>ResetTimer</c>.</summary>
    [PreserveSig]
    int ResetTimer();

    /// <summary>Slot 17, <c>PauseTimer</c>.</summary>
    [PreserveSig]
    int PauseTimer();

    /// <summary>Slot 18, <c>ResumeTimer</c>.</summary>
    [PreserveSig]
    int ResumeTimer();
}
