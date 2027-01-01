namespace Oire.Stilion.Engine.Utils.Constants;

/// <summary>
/// Windows errors (<c>winerror.h</c>) as the <see cref="Exception.HResult"/> .NET gives an
/// <see cref="IOException"/> or an <see cref="UnauthorizedAccessException"/> on Windows:
/// <c>HRESULT_FROM_WIN32</c> of the error. Linux gives these exceptions other numbers.
/// </summary>
internal static class HResult {
    /// <summary>
    /// <c>ERROR_ACCESS_DENIED</c>. .NET gives it as an <see cref="UnauthorizedAccessException"/>, but for a folder that
    /// can't be renamed, whose <see cref="IOException"/> has it: the user may not, or a file in it is open.
    /// </summary>
    public const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>
    /// <c>ERROR_SHARING_VIOLATION</c>: another process has the file open in a way that refuses
    /// what was asked.
    /// </summary>
    public const int SharingViolation = unchecked((int)0x80070020);

    /// <summary><c>ERROR_LOCK_VIOLATION</c>: another process has locked a part of the file.</summary>
    public const int LockViolation = unchecked((int)0x80070021);

    /// <summary><c>ERROR_FILE_EXISTS</c>: creating a file that is there.</summary>
    public const int FileExists = unchecked((int)0x80070050);

    /// <summary><c>ERROR_ALREADY_EXISTS</c>: creating a folder, or moving to a name, that is there.</summary>
    public const int AlreadyExists = unchecked((int)0x800700B7);

    /// <summary>
    /// <c>ERROR_UNABLE_TO_REMOVE_REPLACED</c>: <c>ReplaceFile</c> couldn't take the file it replaces
    /// away; both files keep their names.
    /// </summary>
    public const int UnableToRemoveReplaced = unchecked((int)0x80070497);

    /// <summary>
    /// <c>ERROR_UNABLE_TO_MOVE_REPLACEMENT</c>: <c>ReplaceFile</c> couldn't rename the replacement;
    /// the file it replaces keeps its name.
    /// </summary>
    public const int UnableToMoveReplacement = unchecked((int)0x80070498);

    /// <summary>
    /// <c>ERROR_UNABLE_TO_MOVE_REPLACEMENT_2</c>: <c>ReplaceFile</c> couldn't rename the replacement,
    /// and the file it replaces is left under another name.
    /// </summary>
    public const int UnableToMoveReplacement2 = unchecked((int)0x80070499);
}
