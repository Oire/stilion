namespace Oire.Stilion.Tools;

/// <summary>A tool couldn't be downloaded. Its message is for the log, never for the user.</summary>
internal sealed class ToolDownloadException: Exception {
    /// <param name="error">Why, as far as the user is told.</param>
    /// <param name="message">What went wrong, in English.</param>
    /// <param name="innerException">What it came from; null for nothing.</param>
    public ToolDownloadException(ToolDownloadError error, string message, Exception? innerException = null)
        : base(message, innerException) => Error = error;

    /// <summary>Why, as far as the user is told.</summary>
    public ToolDownloadError Error { get; }
}
