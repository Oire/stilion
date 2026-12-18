namespace Oire.Punctum.Utils.Constants;

/// <summary>The <c>HRESULT</c>s Punctum tells apart, from <c>winerror.h</c> and <c>sherrors.h</c>.</summary>
internal static class HResult {
    /// <summary><c>S_OK</c> (<c>winerror.h</c>).</summary>
    public const int Ok = 0;

    /// <summary><c>S_FALSE</c> (<c>winerror.h</c>): success, with the answer no.</summary>
    public const int False = 1;

    /// <summary><c>E_NOTIMPL</c> (<c>winerror.h</c>): the method isn't implemented.</summary>
    public const int NotImplemented = unchecked((int)0x80004001);

    /// <summary><c>E_FAIL</c> (<c>winerror.h</c>): an unspecified failure.</summary>
    public const int Fail = unchecked((int)0x80004005);

    /// <summary><c>E_ABORT</c> (<c>winerror.h</c>): the operation was stopped.</summary>
    public const int Abort = unchecked((int)0x80004004);

    /// <summary><c>HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND)</c> (<c>winerror.h</c>).</summary>
    public const int FileNotFound = unchecked((int)0x80070002);

    /// <summary><c>HRESULT_FROM_WIN32(ERROR_PATH_NOT_FOUND)</c> (<c>winerror.h</c>).</summary>
    public const int PathNotFound = unchecked((int)0x80070003);

    /// <summary><c>HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED)</c> (<c>winerror.h</c>).</summary>
    public const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>
    /// <c>COPYENGINE_E_REQUIRES_ELEVATION</c> (<c>sherrors.h</c>): the shell's file operation needs
    /// administrator rights.
    /// </summary>
    public const int CopyEngineRequiresElevation = unchecked((int)0x80270002);

    /// <summary>
    /// <c>HRESULT_FROM_WIN32(ERROR_SHARING_VIOLATION)</c> (<c>winerror.h</c>): another process has
    /// the file open in a way that refuses what was asked.
    /// </summary>
    public const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>
    /// <c>HRESULT_FROM_WIN32(ERROR_LOCK_VIOLATION)</c> (<c>winerror.h</c>): another process has
    /// locked a part of the file.
    /// </summary>
    public const int LockViolation = unchecked((int)0x80070021);

    /// <summary>
    /// <c>COPYENGINE_E_SHARING_VIOLATION_SRC</c> (<c>sherrors.h</c>): the shell's file operation met a
    /// sharing violation on the item it moves.
    /// </summary>
    public const int CopyEngineSharingViolationSource = unchecked((int)0x80270027);

    /// <summary>
    /// <c>COPYENGINE_E_SHARING_VIOLATION_DEST</c> (<c>sherrors.h</c>): the shell's file operation met
    /// a sharing violation where it moves the item to.
    /// </summary>
    public const int CopyEngineSharingViolationDestination = unchecked((int)0x80270028);
}
