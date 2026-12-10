using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Ui;
using TextMateSharp.Grammars;
using CommandLine = Oire.Punctum.Utils.Constants.CommandLine;
using ExitCode = Oire.Punctum.Utils.Constants.ExitCode;
using RichEdit = Oire.Punctum.Utils.Constants.RichEdit;

namespace Oire.Punctum.Measuring;

/// <summary>
/// Measures coloring against the coloring spike's budgets, run with <c>--measure-coloring --out
/// &lt;file&gt;</c>: for each sample language and each <see cref="RangeMode"/>, it opens a sample
/// from <see cref="SampleSources"/> in a real <see cref="SpikeWindow"/> and times opening it,
/// tokenizing it all, typing at its start, middle and end, opening and closing a block comment near
/// the top, and scrolling down by a screen.
/// </summary>
/// <remarks>
/// <para>
/// Every member must be called on the GUI thread, inside <c>Application.Run</c>: the measurer
/// waits for the idle time in which the controller tokenizes the lines not in view.
/// </para>
/// <para>
/// A keystroke is a character written with <see cref="WxKit.TextCtrl.WriteText"/>, which raises
/// <see cref="WxKit.TextCtrl.TextChanged"/> as typing does, and the controller colors before the
/// write returns, so it's timed from the write to the last color set. Repainting isn't timed. A
/// scroll is <c>EM_SCROLL</c> with <c>SB_PAGEDOWN</c>, timed until
/// <see cref="ColoringController.ColorVisibleLines()"/> has colored what came into view, as the
/// idle time after a Page Down would. Both happen once every line is tokenized.
/// </para>
/// </remarks>
internal static class ColoringMeasurer {
    /// <summary>What the keystrokes type, over and over: no quote, slash or bracket, so no state changes.</summary>
    private const string TypedText = "total = count + 42; ";

    /// <summary>How many lines the tokenizer is warmed up with before the full load is timed: more than one sample block.</summary>
    private const int WarmUpLineCount = 200;

    /// <summary>How long the idle tokenizing of one sample may take before the run gives up.</summary>
    private static readonly TimeSpan TokenizingTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Measures with <paramref name="options"/> and writes the measurements as JSON to
    /// <paramref name="outputPath"/>, or what failed to <paramref name="failureFile"/>.
    /// </summary>
    /// <param name="options">What to measure.</param>
    /// <param name="outputPath">The JSON file; its folder is created if needed. Null or empty fails the run.</param>
    /// <param name="failureFile">Where to write what failed. It's deleted first, so it exists only after a failed run.</param>
    /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.Error"/> when the run failed.</returns>
    public static async Task<int> RunAsync(MeasuringOptions options, string? outputPath, string failureFile) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrEmpty(failureFile);

        File.Delete(failureFile);
        try {
            if (String.IsNullOrEmpty(outputPath)) {
                throw new ArgumentException(
                    $"{CommandLine.MeasureColoring} needs {CommandLine.Out} and the file to write the measurements to.",
                    nameof(outputPath)
                );
            }

            var measurements = await MeasureAsync(options);
            var path = Path.GetFullPath(outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, ToJson(measurements));
            return ExitCode.Success;
        } catch (Exception ex) {
            // The published executable has no console: the failure file is where it reports.
            await File.WriteAllTextAsync(failureFile, $"Measuring coloring failed: {ex}");
            return ExitCode.Error;
        }
    }

    /// <summary>Measures every language and range mode in <paramref name="options"/>.</summary>
    public static async Task<ColoringMeasurements> MeasureAsync(MeasuringOptions options) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.LineCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.KeystrokeCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.CommentCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.PageDownCount, 1);

        var measuredAt = DateTimeOffset.Now;
        GrammarCatalog catalog = new();
        var lightPlus = catalog.LoadTheme(ThemeName.LightPlus);
        List<SampleMeasurements> samples = [];
        foreach (var language in options.Languages) {
            foreach (var mode in options.RangeModes) {
                samples.Add(await MeasureSampleAsync(catalog, lightPlus, language, mode, options));
            }
        }

        return new ColoringMeasurements(
            measuredAt,
            GetProcessorName(),
            $"Windows {Environment.OSVersion.Version}",
            RuntimeInformation.FrameworkDescription,
            IsNativeAot: !RuntimeFeature.IsDynamicCodeSupported,
#if DEBUG
            IsDebugBuild: true,
#else
            IsDebugBuild: false,
#endif
            options.LineCount,
            samples
        );
    }

    /// <summary>The measurements as JSON, through <see cref="MeasurementsJsonContext"/>.</summary>
    public static string ToJson(ColoringMeasurements measurements) =>
        JsonSerializer.Serialize(measurements, MeasurementsJsonContext.Default.ColoringMeasurements);

    /// <summary>The measurements in <paramref name="json"/>, through <see cref="MeasurementsJsonContext"/>.</summary>
    public static ColoringMeasurements FromJson(string json) =>
        JsonSerializer.Deserialize(json, MeasurementsJsonContext.Default.ColoringMeasurements)
        ?? throw new JsonException("The JSON holds no measurements.");

    /// <summary>
    /// The line the comments are typed on, near the top: the first line of the first block that's
    /// code (not inside a comment, a string or HTML), whatever the line before it.
    /// </summary>
    internal static string GetCommentAnchor(SampleLanguage language) => language switch {
        SampleLanguage.CSharp => "namespace ",
        SampleLanguage.Php => "namespace ",
        SampleLanguage.Cpp => "namespace ",
        SampleLanguage.JavaScript => "const ",
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, null),
    };

    private static async Task<SampleMeasurements> MeasureSampleAsync(
        GrammarCatalog catalog,
        ThemeColors theme,
        SampleLanguage language,
        RangeMode mode,
        MeasuringOptions options
    ) {
        var extension = SampleSources.GetExtension(language);
        var text = SampleSources.Build(language, options.LineCount);
        var anchor = GetCommentAnchor(language);
        var anchorLines = FindLinesStartingWith(text, anchor);
        if (anchorLines.Count == 0) {
            throw new InvalidOperationException($"The {language} sample has no line starting with \"{anchor}\".");
        }

        var fullLoad = MeasureFullLoad(catalog, theme, language, extension, text);

        SpikeWindow window = new();
        try {
            window.Show();
            window.RangeMode = mode;
            // The grammar loads here, so every language is opened with its grammar loaded, as the
            // window loads C#'s when it's created.
            window.ShowText(String.Empty, extension);
            await LetTheWindowSettle();

            var started = Stopwatch.GetTimestamp();
            window.ShowText(text, extension);
            var open = Stopwatch.GetElapsedTime(started);
            var tokenizedIn = await WaitUntilTokenized(window);

            var pageDown = MeasurePageDown(window, options.PageDownCount);
            await LetTheWindowSettle();
            var (commentOpened, commentClosed) = MeasureComments(window, anchorLines[0], options.CommentCount);
            await LetTheWindowSettle();
            var middle = anchorLines.FirstOrDefault(line => line >= options.LineCount / 2, anchorLines[^1]);
            var typingAtStart = MeasureTyping(window, anchorLines[0], options.KeystrokeCount);
            await LetTheWindowSettle();
            var typingInMiddle = MeasureTyping(window, middle, options.KeystrokeCount);
            await LetTheWindowSettle();
            var typingAtEnd = MeasureTyping(window, anchorLines[^1], options.KeystrokeCount);
            await LetTheWindowSettle();

            var withoutBlockComments = WithoutBlockComments(text);
            window.ShowText(withoutBlockComments, extension);
            await WaitUntilTokenized(window);
            var (openedToEnd, closedToEnd) = MeasureComments(
                window,
                FindLinesStartingWith(withoutBlockComments, anchor)[0],
                options.CommentCount
            );

            return new SampleMeasurements(
                language,
                mode,
                open.TotalMilliseconds,
                fullLoad.TotalMilliseconds,
                tokenizedIn.TotalMilliseconds,
                typingAtStart,
                typingInMiddle,
                typingAtEnd,
                commentOpened,
                commentClosed,
                openedToEnd,
                closedToEnd,
                pageDown
            );
        } finally {
            window.Close(force: true);
        }
    }

    /// <summary>
    /// Times <see cref="LineTokenizer.Load"/> of the whole <paramref name="text"/>, after a load
    /// of a shorter sample has compiled the grammar's expressions, so every language and range
    /// mode is timed warm.
    /// </summary>
    private static TimeSpan MeasureFullLoad(
        GrammarCatalog catalog,
        ThemeColors theme,
        SampleLanguage language,
        string extension,
        string text
    ) {
        var grammar = catalog.FindGrammar(extension)
            ?? throw new InvalidOperationException($"The {language} grammar didn't load.");
        LineTokenizer tokenizer = new(grammar, theme);
        tokenizer.Load(SampleSources.Build(language, WarmUpLineCount));

        var started = Stopwatch.GetTimestamp();
        tokenizer.Load(text);
        return Stopwatch.GetElapsedTime(started);
    }

    /// <summary>Scrolls down by a screen <paramref name="count"/> times from the top, timing each until what came into view is colored.</summary>
    private static TimingSeries MeasurePageDown(SpikeWindow window, int count) {
        var editor = window.Editor;
        var coloring = window.Coloring;
        editor.ShowPosition(0);
        coloring.ColorVisibleLines();

        List<(TimeSpan, ColoringTimes)> samples = new(count);
        for (var scroll = 0; scroll < count; scroll++) {
            var started = Stopwatch.GetTimestamp();
            NativeMethods.SendMessage(editor.NativeHandle, RichEdit.EmScroll, RichEdit.SbPageDown, 0);
            var times = coloring.ColorVisibleLines();
            samples.Add((Stopwatch.GetElapsedTime(started), times));
        }

        return TimingSeries.Of(samples);
    }

    /// <summary>
    /// Types <paramref name="count"/> characters at the end of <paramref name="line"/>, with the
    /// line at the top of the view, timing each.
    /// </summary>
    private static TimingSeries MeasureTyping(SpikeWindow window, int line, int count) {
        var editor = window.Editor;
        var coloring = window.Coloring;
        var (_, end) = GetLineBounds(editor.Value, line);
        ShowLine(window, end);
        editor.SetSelection(end, end);

        List<(TimeSpan, ColoringTimes)> samples = new(count);
        for (var keystroke = 0; keystroke < count; keystroke++) {
            var at = keystroke % TypedText.Length;
            samples.Add(TimeKeystroke(window, TypedText[at..(at + 1)]));
        }

        return TimingSeries.Of(samples);
    }

    /// <summary>
    /// <paramref name="count"/> times: types <c>/*</c> at the start of <paramref name="line"/> and
    /// <c>*/</c> at its end, timing the keystroke that opens the comment and the one that closes
    /// it, then puts the line back as it was.
    /// </summary>
    /// <exception cref="InvalidOperationException">The <c>/*</c> opened no comment.</exception>
    private static (TimingSeries Opened, TimingSeries Closed) MeasureComments(SpikeWindow window, int line, int count) {
        var editor = window.Editor;
        var (start, end) = GetLineBounds(editor.Value, line);
        var original = editor.Value[start..end];
        ShowLine(window, start);

        List<(TimeSpan, ColoringTimes)> opened = new(count);
        List<(TimeSpan, ColoringTimes)> closed = new(count);
        for (var comment = 0; comment < count; comment++) {
            editor.SetSelection(start, start);
            editor.WriteText("/");
            var opening = TimeKeystroke(window, "*");
            if (opening.Times.RetokenizedLineCount < 2) {
                throw new InvalidOperationException(
                    $"Typing /* at the start of line {line + 1} opened no comment: only that line was tokenized again."
                );
            }

            opened.Add(opening);
            // The line has grown by the two characters typed at its start.
            editor.SetSelection(end + 2, end + 2);
            editor.WriteText("*");
            closed.Add(TimeKeystroke(window, "/"));
            // One edit puts the whole line back, and the state after it is as it was.
            editor.Replace(start, end + 4, original);
        }

        return (TimingSeries.Of(opened), TimingSeries.Of(closed));
    }

    /// <summary>Writes <paramref name="character"/> at the insertion point and times it until the controller has colored it.</summary>
    private static (TimeSpan Total, ColoringTimes Times) TimeKeystroke(SpikeWindow window, string character) {
        var started = Stopwatch.GetTimestamp();
        window.Editor.WriteText(character);
        var total = Stopwatch.GetElapsedTime(started);
        return (total, window.Coloring.LastColoring);
    }

    /// <summary>Scrolls the line holding <paramref name="position"/> to the top of the view and colors what came into view, untimed.</summary>
    private static void ShowLine(SpikeWindow window, int position) {
        window.Editor.ShowPosition(position);
        window.Coloring.ColorVisibleLines();
    }

    /// <summary>Waits until the controller has tokenized every line, and returns how long that took after loading.</summary>
    private static async Task<TimeSpan> WaitUntilTokenized(SpikeWindow window) {
        var coloring = window.Coloring;
        var started = Stopwatch.GetTimestamp();
        while (true) {
            if (coloring.LoadTokenizedIn is { } tokenizedIn) {
                return tokenizedIn;
            }

            if (Stopwatch.GetElapsedTime(started) > TokenizingTimeout) {
                throw new TimeoutException($"The lines weren't all tokenized within {TokenizingTimeout.TotalSeconds} seconds.");
            }

            // The controller tokenizes when the application is idle, which it is while this waits.
            await Task.Delay(1);
        }
    }

    /// <summary>Lets the event loop run for a moment, so the window repaints and pending events are handled.</summary>
    private static Task LetTheWindowSettle() => Task.Delay(50);

    /// <summary>The lines of <paramref name="text"/>, counted from 0, that start with <paramref name="prefix"/>.</summary>
    internal static List<int> FindLinesStartingWith(string text, string prefix) {
        List<int> found = [];
        var line = 0;
        var start = 0;
        while (true) {
            if (String.CompareOrdinal(text, start, prefix, 0, prefix.Length) == 0) {
                found.Add(line);
            }

            var lineBreak = text.IndexOf('\n', start);
            if (lineBreak < 0) {
                return found;
            }

            start = lineBreak + 1;
            line++;
        }
    }

    /// <summary>Where <paramref name="line"/> of <paramref name="text"/> starts, and where it ends, before its line break.</summary>
    internal static (int Start, int End) GetLineBounds(string text, int line) {
        var start = 0;
        for (var current = 0; current < line; current++) {
            start = text.IndexOf('\n', start) + 1;
            if (start == 0) {
                throw new ArgumentOutOfRangeException(nameof(line), line, "The text has fewer lines.");
            }
        }

        var end = text.IndexOf('\n', start);
        return (start, end < 0 ? text.Length : end);
    }

    /// <summary>
    /// <paramref name="text"/> with its block comments made line comments, so a <c>/*</c> typed in
    /// it runs to the end of the file.
    /// </summary>
    internal static string WithoutBlockComments(string text) =>
        text.Replace("/*", "//", StringComparison.Ordinal).Replace("*/", "//", StringComparison.Ordinal);

    /// <summary>The processor's name, as Windows keeps it in the registry.</summary>
    private static string GetProcessorName() {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "unknown";
    }
}
