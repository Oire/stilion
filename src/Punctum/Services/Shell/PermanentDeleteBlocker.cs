using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Utils.Constants;

namespace Oire.Punctum.Services.Shell;

/// <summary>
/// Listens to a delete through <see cref="IFileOperation"/>, stops it when the item would be deleted
/// for good rather than go to the Recycle Bin (on a drive with no bin, or too large for it), and
/// keeps what happened to the item.
/// </summary>
[GeneratedComClass]
internal sealed partial class PermanentDeleteBlocker: IFileOperationProgressSink {
    /// <summary>Whether a delete was stopped because the item would have been deleted for good.</summary>
    public bool StoppedPermanentDelete { get; private set; }

    /// <summary>Whether the shell said how the delete went: false when it never got that far.</summary>
    public bool WasDeleteReported { get; private set; }

    /// <summary>The delete's <c>HRESULT</c>, once <see cref="WasDeleteReported"/>.</summary>
    public int DeleteResult { get; private set; }

    /// <summary>Whether the item reached the Recycle Bin: the shell named it there.</summary>
    public bool WasRecycled { get; private set; }

    public int PreDeleteItem(uint flags, nint item) {
        if ((flags & FileOperation.DeleteRecycleIfPossible) != 0) {
            return HResult.Ok;
        }

        StoppedPermanentDelete = true;
        return HResult.Abort;
    }

    public int PostDeleteItem(uint flags, nint item, int deleteResult, nint newlyCreated) {
        WasDeleteReported = true;
        DeleteResult = deleteResult;
        WasRecycled = newlyCreated != 0;
        return HResult.Ok;
    }

    public int StartOperations() => HResult.Ok;

    public int FinishOperations(int result) => HResult.Ok;

    public int PreRenameItem(uint flags, nint item, nint newName) => HResult.Ok;

    public int PostRenameItem(uint flags, nint item, nint newName, int renameResult, nint newlyCreated) =>
        HResult.Ok;

    public int PreMoveItem(uint flags, nint item, nint destinationFolder, nint newName) => HResult.Ok;

    public int PostMoveItem(
        uint flags,
        nint item,
        nint destinationFolder,
        nint newName,
        int moveResult,
        nint newlyCreated
    ) => HResult.Ok;

    public int PreCopyItem(uint flags, nint item, nint destinationFolder, nint newName) => HResult.Ok;

    public int PostCopyItem(
        uint flags,
        nint item,
        nint destinationFolder,
        nint newName,
        int copyResult,
        nint newlyCreated
    ) => HResult.Ok;

    public int PreNewItem(uint flags, nint destinationFolder, nint newName) => HResult.Ok;

    public int PostNewItem(
        uint flags,
        nint destinationFolder,
        nint newName,
        nint templateName,
        uint fileAttributes,
        int newResult,
        nint newItem
    ) => HResult.Ok;

    public int UpdateProgress(uint workTotal, uint workSoFar) => HResult.Ok;

    public int ResetTimer() => HResult.Ok;

    public int PauseTimer() => HResult.Ok;

    public int ResumeTimer() => HResult.Ok;
}
