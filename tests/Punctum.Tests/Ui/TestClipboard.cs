using System.Text;
using WxKit;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// The clipboard for paste tests: puts content on it for a test and puts back what it held, with
/// rich text as applications that copy it put it there.
/// </summary>
internal static class TestClipboard {
    /// <summary>
    /// How long each clipboard step of a paste test may take, as another application holds the
    /// clipboard open: well under <see cref="Gui.Timeout"/>, so the step's own message says what
    /// failed.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /// <summary>The text <see cref="PastedRichText"/> holds, as plain text.</summary>
    public const string PastedText = "red ";

    /// <summary>
    /// <see cref="PastedText"/> as rich text, as Visual Studio, WordPad and Word copy it: red,
    /// highlighted in yellow, bold, italic, in Courier New at 20 points.
    /// </summary>
    public const string PastedRichText =
        @"{\rtf1\ansi\deff0{\fonttbl{\f0 Courier New;}}{\colortbl;\red255\green0\blue0;\red255\green255\blue0;}"
        + @"\f0\fs40\cf1\highlight2\b\i red }";

    /// <summary>
    /// Puts <paramref name="content"/> on the clipboard, runs <paramref name="body"/>, and puts back
    /// the text the clipboard had, or empties it.
    /// </summary>
    /// <remarks>
    /// Another application may have the clipboard open for a moment after it changes, as clipboard
    /// history does, so each step is tried until it works. The content is flushed, so the test
    /// process doesn't own the clipboard when it exits. A step that keeps failing says so, with
    /// the clipboard and <paramref name="editor"/> as they were then.
    /// </remarks>
    public static async Task With(ClipboardContent content, TextCtrl editor, Func<Task> body) {
        var saved = Clipboard.GetText();
        var isBodyDone = false;
        try {
            await Gui.WaitUntil(
                () => Clipboard.SetContent(content) && Clipboard.Flush(),
                Timeout,
                () => $"Putting the test's content on the clipboard kept failing. {PasteState.Read(editor)}"
            );
            await body();
            isBodyDone = true;
        } finally {
            try {
                await Gui.WaitUntil(
                    () => saved is null ? Clear() : Clipboard.SetText(saved) && Clipboard.Flush(),
                    Timeout,
                    () => saved is null
                        ? $"Emptying the clipboard kept failing. {PasteState.Read(editor)}"
                        : $"Putting the clipboard's text back kept failing. {PasteState.Read(editor)}"
                );
            } catch (TimeoutException) when (!isBodyDone) {
                // The body's own failure is the one to report.
            }
        }
    }

    /// <summary>
    /// <see cref="PastedRichText"/> with <see cref="PastedText"/> beside it, as an application that
    /// copies rich text puts them on the clipboard.
    /// </summary>
    public static ClipboardContent RichTextContent() {
        ClipboardContent content = new() { Text = PastedText };
        // RichEdit reads the rich text up to its terminating null.
        content.Add(DataFormat.Named(PasteState.RichTextFormat), Encoding.ASCII.GetBytes(PastedRichText + "\0"));
        return content;
    }

    /// <summary>Empties the clipboard; whether it is empty now.</summary>
    /// <remarks>
    /// Through Win32 rather than <see cref="Clipboard.Clear"/>: wxWidgets empties only content the
    /// application put there and hasn't flushed, so after <see cref="Clipboard.Flush"/> it leaves
    /// the rich text in place, and a run that started with an empty clipboard, as CI's does, never
    /// gets it back empty.
    /// </remarks>
    public static bool Clear() {
        if (!NativeMethods.OpenClipboard(0)) {
            return false;
        }

        try {
            NativeMethods.EmptyClipboard();
        } finally {
            NativeMethods.CloseClipboard();
        }

        return !Clipboard.HasText;
    }
}
