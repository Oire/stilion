using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Engine.Workspaces;
using Oire.Punctum.Services.Shell;
using Oire.Punctum.Utils.Constants;
using InteropMethods = Oire.Punctum.Interop.NativeMethods;

namespace Oire.Punctum.Services;

/// <summary>
/// Windows' Recycle Bin, through the shell's <c>IFileOperation</c> as File Explorer uses it: no
/// window, question or progress of its own, and never a delete for good in its place.
/// </summary>
/// <remarks>
/// <c>SHFileOperationW</c> with <c>FOF_ALLOWUNDO</c> is simpler, but with no question allowed it
/// deletes an item the bin can't take (on a drive with no bin, a network share, or too large for
/// the bin) for good, without a word. <c>IFileOperation</c> says, before each delete, whether the
/// item is going to the bin, and <see cref="PermanentDeleteBlocker"/> stops it when it isn't. Each
/// move runs on a thread of its own in a single-threaded apartment, as the shell expects, so it
/// neither blocks nor depends on the caller's thread.
/// </remarks>
internal sealed class WindowsRecycleBin: IRecycleBin {
    /// <summary>Wraps the file operation's pointer into an <see cref="IFileOperation"/>.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    /// <inheritdoc/>
    public Task RecycleAsync(string path, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (cancellationToken.IsCancellationRequested) {
            return Task.FromCanceled(cancellationToken);
        }

        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() => {
            try {
                Recycle(path);
                done.SetResult();
            } catch (Exception exception) {
                done.SetException(exception);
            }
        }) {
            IsBackground = true,
            Name = "Recycle Bin",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static void Recycle(string path) {
        var fileOperation = CreateFileOperation(path);
        nint item = 0;
        try {
            Guid shellItemId = new(FileOperation.IidShellItem);
            var result = NativeMethods.SHCreateItemFromParsingName(path, 0, in shellItemId, out item);
            ThrowIfFailed(result, path, "finding the item");

            result = fileOperation.SetOperationFlags(
                FileOperation.NoUi | FileOperation.AllowUndo | FileOperation.RecycleOnDelete
            );
            ThrowIfFailed(result, path, "setting the operation's flags");

            PermanentDeleteBlocker blocker = new();
            result = fileOperation.Advise(blocker, out var cookie);
            ThrowIfFailed(result, path, "listening to the operation");
            int performed;
            try {
                result = fileOperation.DeleteItem(item, 0);
                ThrowIfFailed(result, path, "queuing the delete");
                performed = fileOperation.PerformOperations();
            } finally {
                fileOperation.Unadvise(cookie);
            }

            if (blocker.StoppedPermanentDelete) {
                throw new WorkspaceException(
                    WorkspaceError.Other,
                    path,
                    $"Moving {path} to the Recycle Bin: the bin can't take it, and it was left where it is."
                );
            }

            if (blocker.WasDeleteReported) {
                ThrowIfFailed(blocker.DeleteResult, path, "moving it");
            }

            ThrowIfFailed(performed, path, "moving it");
            fileOperation.GetAnyOperationsAborted(out var aborted);
            if (aborted || !blocker.WasRecycled) {
                throw new WorkspaceException(
                    WorkspaceError.Other,
                    path,
                    $"Moving {path} to the Recycle Bin: the shell stopped before the item reached the bin."
                );
            }
        } finally {
            if (item != 0) {
                Marshal.Release(item);
            }

            ((ComObject)(object)fileOperation).FinalRelease();
        }
    }

    private static IFileOperation CreateFileOperation(string path) {
        Guid classId = new(FileOperation.ClsidFileOperation);
        Guid interfaceId = new(FileOperation.IidFileOperation);
        var result = InteropMethods.CoCreateInstance(
            in classId,
            0,
            ClassContext.InProcessServer,
            in interfaceId,
            out var pointer
        );
        ThrowIfFailed(result, path, "creating the shell's file operation");
        try {
            // A wrapper of its own, so the final release touches no one else's.
            return (IFileOperation)ComWrappers.GetOrCreateObjectForComInstance(
                pointer,
                CreateObjectFlags.UniqueInstance
            );
        } finally {
            Marshal.Release(pointer);
        }
    }

    private static void ThrowIfFailed(int result, string path, string step) {
        if (result >= 0) {
            return;
        }

        var error = result switch {
            HResult.FileNotFound or HResult.PathNotFound => WorkspaceError.NotFound,
            HResult.AccessDenied or HResult.CopyEngineRequiresElevation => WorkspaceError.AccessDenied,
            HResult.SharingViolation
                or HResult.LockViolation
                or HResult.CopyEngineSharingViolationSource
                or HResult.CopyEngineSharingViolationDestination => WorkspaceError.InUse,
            _ => WorkspaceError.Other,
        };
        throw new WorkspaceException(
            error,
            path,
            $"Moving {path} to the Recycle Bin failed {step} (0x{result:X8}).",
            Marshal.GetExceptionForHR(result)
        );
    }
}
