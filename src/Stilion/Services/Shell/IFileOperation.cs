using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Services.Shell;

/// <summary>
/// The shell's <c>IFileOperation</c> (<c>ShObjIdl_core.h</c>): copies, moves, renames and deletes
/// as File Explorer does, the Recycle Bin included.
/// </summary>
/// <remarks>
/// The source generator builds the vtable in declaration order, so every method of the header is
/// here in its exact place: the ones Stilion calls are typed, every other one is a placeholder
/// named <c>Unused…</c> after the slot it holds, and is never called. The comment on each slot is
/// its vtable index, counting <c>IUnknown</c>'s three. Every method returns its <c>HRESULT</c>, for
/// the caller to tell failures apart. A shell item is passed as its raw <c>IShellItem</c> pointer.
/// </remarks>
[GeneratedComInterface]
[Guid(FileOperation.IidFileOperation)]
internal partial interface IFileOperation {
    /// <summary>Slot 3, <c>Advise</c>: <paramref name="sink"/> hears of the operations from now on.</summary>
    [PreserveSig]
    int Advise(IFileOperationProgressSink sink, out uint cookie);

    /// <summary>Slot 4, <c>Unadvise</c>: the sink <see cref="Advise"/> gave <paramref name="cookie"/> for hears no more.</summary>
    [PreserveSig]
    int Unadvise(uint cookie);

    /// <summary>Slot 5, <c>SetOperationFlags</c>: <c>FOF_</c> and <c>FOFX_</c> flags (<see cref="FileOperation"/>).</summary>
    [PreserveSig]
    int SetOperationFlags(uint operationFlags);

    /// <summary>Slot 6, <c>SetProgressMessage</c>.</summary>
    void UnusedSetProgressMessage();

    /// <summary>Slot 7, <c>SetProgressDialog</c>.</summary>
    void UnusedSetProgressDialog();

    /// <summary>Slot 8, <c>SetProperties</c>.</summary>
    void UnusedSetProperties();

    /// <summary>Slot 9, <c>SetOwnerWindow</c>.</summary>
    void UnusedSetOwnerWindow();

    /// <summary>Slot 10, <c>ApplyPropertiesToItem</c>.</summary>
    void UnusedApplyPropertiesToItem();

    /// <summary>Slot 11, <c>ApplyPropertiesToItems</c>.</summary>
    void UnusedApplyPropertiesToItems();

    /// <summary>Slot 12, <c>RenameItem</c>.</summary>
    void UnusedRenameItem();

    /// <summary>Slot 13, <c>RenameItems</c>.</summary>
    void UnusedRenameItems();

    /// <summary>Slot 14, <c>MoveItem</c>.</summary>
    void UnusedMoveItem();

    /// <summary>Slot 15, <c>MoveItems</c>.</summary>
    void UnusedMoveItems();

    /// <summary>Slot 16, <c>CopyItem</c>.</summary>
    void UnusedCopyItem();

    /// <summary>Slot 17, <c>CopyItems</c>.</summary>
    void UnusedCopyItems();

    /// <summary>
    /// Slot 18, <c>DeleteItem</c>: queues <paramref name="item"/>, an <c>IShellItem</c> pointer, for
    /// deletion; <paramref name="itemSink"/> is a sink for this item alone, or 0.
    /// </summary>
    [PreserveSig]
    int DeleteItem(nint item, nint itemSink);

    /// <summary>Slot 19, <c>DeleteItems</c>.</summary>
    void UnusedDeleteItems();

    /// <summary>Slot 20, <c>NewItem</c>.</summary>
    void UnusedNewItem();

    /// <summary>Slot 21, <c>PerformOperations</c>: carries out what was queued.</summary>
    [PreserveSig]
    int PerformOperations();

    /// <summary>Slot 22, <c>GetAnyOperationsAborted</c>: whether any operation was stopped before it finished.</summary>
    [PreserveSig]
    int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool anyOperationsAborted);
}
