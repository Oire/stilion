namespace Oire.Stilion.Measuring;

/// <summary>The keystrokes of one sample, typed with one <see cref="KeystrokeMethod"/>.</summary>
/// <param name="Method">How each character was typed.</param>
/// <param name="TypingAtStart">Keystrokes near the start of the file.</param>
/// <param name="TypingInMiddle">Keystrokes in the middle of the file.</param>
/// <param name="TypingAtEnd">Keystrokes on the last line.</param>
/// <param name="CommentOpened">
/// The <c>*</c> of a <c>/*</c> typed near the top: the comment runs to the next <c>*/</c> in the
/// sample, and the lines up to it are tokenized again.
/// </param>
/// <param name="CommentClosed">The <c>/</c> of the <c>*/</c> that closes that comment on the same line.</param>
/// <param name="CommentOpenedToEnd">
/// As <paramref name="CommentOpened"/>, in the sample with its block comments made line comments,
/// so the comment runs to the end of the file and every line after it is tokenized again.
/// </param>
/// <param name="CommentClosedToEnd">As <paramref name="CommentClosed"/>, in that sample.</param>
internal sealed record KeystrokeMeasurements(
    KeystrokeMethod Method,
    TimingSeries TypingAtStart,
    TimingSeries TypingInMiddle,
    TimingSeries TypingAtEnd,
    TimingSeries CommentOpened,
    TimingSeries CommentClosed,
    TimingSeries CommentOpenedToEnd,
    TimingSeries CommentClosedToEnd
);
