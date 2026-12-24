namespace Oire.Stilion.Documents;

/// <summary>About what opening a file whole takes, as measured (plan 004, Task 12a): a guess, for what the user is told.</summary>
/// <param name="Time">How long putting its text into the editor takes.</param>
/// <param name="Memory">How many bytes of memory it needs at its most, while it opens.</param>
internal sealed record OpeningCost(TimeSpan Time, long Memory) {
    /// <summary>A megabyte, in bytes.</summary>
    private const double Megabyte = 1024 * 1024;

    /// <summary>The time each megabyte of a file takes, nearly all of it RichEdit's: 75 to 125 ms, as busy as the computer is.</summary>
    private const double MillisecondsPerMegabyte = 100;

    /// <summary>The memory each byte of a file needs: its text in RichEdit, in the change tracker, and as it was read.</summary>
    private const int MemoryPerByte = 8;

    /// <summary>What opening a file of <paramref name="size"/> bytes takes.</summary>
    public static OpeningCost Of(long size) =>
        new(TimeSpan.FromMilliseconds(size / Megabyte * MillisecondsPerMegabyte), size * MemoryPerByte);
}
