using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Services;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils;
using TextMateSharp.Grammars;
using WxKit;
using App = Oire.Punctum.Utils.Constants.App;
using CommandLine = Oire.Punctum.Utils.Constants.CommandLine;
using ControlText = Oire.Punctum.Engine.Utils.Constants.ControlText;
using ExitCode = Oire.Punctum.Utils.Constants.ExitCode;
using NativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;
using RichEdit = Oire.Punctum.Utils.Constants.RichEdit;
using WindowMessage = Oire.Punctum.Utils.Constants.WindowMessage;

namespace Oire.Punctum.Measuring;

/// <summary>
/// Measures coloring against the coloring spike's budgets, run with <c>--measure-coloring --out
/// &lt;file&gt;</c>: for each sample language, it opens a sample
/// from <see cref="SampleSources"/> in a real <see cref="MainWindow"/> and times opening it,
/// tokenizing it all, typing at its start, middle and end, opening and closing a block comment near
/// the top, and scrolling down by a screen.
/// </summary>
/// <remarks>
/// <para>
/// Every member must be called on the GUI thread, inside <c>Application.Run</c>: the measurer
/// waits for the idle time in which the controller tokenizes the lines not in view.
/// </para>
/// <para>
/// A keystroke is a character typed in each <see cref="KeystrokeMethod"/>: each raises
/// <see cref="WxKit.TextCtrl.TextChanged"/> as typing does, and the controller colors before the
/// keystroke returns, so it's timed from the keystroke to the last color set. Repainting isn't timed. A
/// scroll is <c>EM_SCROLL</c> with <c>SB_PAGEDOWN</c>, timed until
/// <see cref="ColoringController.ColorVisibleLines()"/> has colored what came into view, as the
/// idle time after a Page Down would. Both happen once every line is tokenized.
/// </para>
/// </remarks>
internal static class ColoringMeasurer {
    /// <summary>What the keystrokes type, over and over: no quote, slash or bracket, so no state changes.</summary>
    private const string TypedText = "total = count + 42; ";

    /// <summary>
    /// How many lines the tokenizer is warmed up with before the full load is timed: more than one
    /// sample block.
    /// </summary>
    private const int WarmUpLineCount = 200;

    /// <summary>How long the idle tokenizing of one sample may take before the run gives up.</summary>
    private static readonly TimeSpan TokenizingTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The name of the hidden window that keeps the event loop running until the measurements, or
    /// what failed, are written.
    /// </summary>
    internal const string KeeperName = "punctum-measuring";

    /// <summary>
    /// Measures with <paramref name="options"/> and writes the measurements as JSON to
    /// <paramref name="outputPath"/>, or what failed to <paramref name="failureFile"/>.
    /// </summary>
    /// <param name="options">What to measure.</param>
    /// <param name="outputPath">The JSON file; its folder is created if needed. Null or empty fails the run.</param>
    /// <param name="failureFile">
    /// Where to write what failed. It's deleted first, so it exists only after a failed run.
    /// </param>
    /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.Error"/> when the run failed.</returns>
    public static Task<int> RunAsync(MeasuringOptions options, string? outputPath, string failureFile) =>
        RunAsync(options, outputPath, failureFile, (path, text) => File.WriteAllTextAsync(path, text));

    /// <summary>
    /// <see cref="RunAsync(MeasuringOptions, String, String)"/>, writing each file with
    /// <paramref name="write"/>, which takes its path and its text.
    /// </summary>
    /// <remarks>
    /// wxWidgets ends the event loop once the last top-level window is gone, and each sample closes
    /// its window before the next opens: a hidden window of its own, named
    /// <see cref="KeeperName"/>, keeps the loop running while the files are written, so the
    /// continuation after the writing runs and the run ends with its result.
    /// </remarks>
    internal static async Task<int> RunAsync(
        MeasuringOptions options,
        string? outputPath,
        string failureFile,
        Func<string, string, Task> write
    ) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrEmpty(failureFile);
        ArgumentNullException.ThrowIfNull(write);

        File.Delete(failureFile);
        Frame keeper = new(null, App.Name);
        keeper.Name = KeeperName;
        try {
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
                await write(path, ToJson(measurements));
                return ExitCode.Success;
            } catch (Exception ex) {
                // The published executable has no console: the failure file is where it reports.
                await write(failureFile, $"Measuring coloring failed: {ex}");
                return ExitCode.Error;
            }
        } finally {
            keeper.Destroy();
        }
    }

    /// <summary>Measures every language in <paramref name="options"/>.</summary>
    public static async Task<ColoringMeasurements> MeasureAsync(MeasuringOptions options) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.LineCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.KeystrokeCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.CommentCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.PageDownCount, 1);
        if (options.KeystrokeMethods.Count == 0 || !options.KeystrokeMethods.All(Enum.IsDefined)) {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                String.Join(", ", options.KeystrokeMethods),
                "The keystrokes need at least one way of typing, each a KeystrokeMethod."
            );
        }

        var measuredAt = DateTimeOffset.Now;
        GrammarCatalog catalog = new();
        var lightPlus = catalog.LoadTheme(ThemeName.LightPlus);
        List<SampleMeasurements> samples = [];
        foreach (var language in options.Languages) {
            samples.Add(await MeasureSampleAsync(catalog, lightPlus, language, options));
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
        MeasuringOptions options
    ) {
        var extension = SampleSources.GetExtension(language);
        var text = SampleSources.Build(language, options.LineCount);
        var anchorLines = FindAnchorLines(text, language);

        var fullLoad = MeasureFullLoad(catalog, theme, language, extension, text);

        // Announcing through its live region alone: nothing is announced, and prism's polling for
        // screen readers would run beside the measurements.
        var folders = AppFolders.ForCheckRun();
        // The defaults: the measurements read no setting, and a check run leaves the user's alone.
        MainWindow window = new(folders, new SettingsService(folders), static region => new LiveRegionAnnouncer(region));
        try {
            window.Show();
            // The grammar loads here, so every language is opened with its grammar loaded, as the
            // spike window loaded C#'s when it was created.
            window.ShowText(String.Empty, extension);
            await LetTheWindowSettle(options);

            var started = Stopwatch.GetTimestamp();
            window.ShowText(text, extension);
            var open = Stopwatch.GetElapsedTime(started);
            var opening = window.Coloring.LastColoring;
            var tokenizedIn = await WaitUntilTokenized(window.Page);

            var pageDown = MeasurePageDown(window.Page, options.PageDownCount);
            await LetTheWindowSettle(options);
            var middle = anchorLines.FirstOrDefault(line => line >= options.LineCount / 2, anchorLines[^1]);
            List<(KeystrokeMethod Method, TimingSeries Opened, TimingSeries Closed, TimingSeries[] Typing)>
                keystrokes = [];
            foreach (var method in options.KeystrokeMethods) {
                var (commentOpened, commentClosed) =
                    await MeasureComments(window.Page, method, anchorLines[0], options.CommentCount);
                await LetTheWindowSettle(options);
                List<TimingSeries> typing = [];
                foreach (var line in new[] { anchorLines[0], middle, anchorLines[^1] }) {
                    typing.Add(MeasureTyping(window.Page, method, line, options.KeystrokeCount));
                    await LetTheWindowSettle(options);
                }

                keystrokes.Add((method, commentOpened, commentClosed, [.. typing]));
            }

            var withoutBlockComments = WithoutBlockComments(text);
            window.ShowText(withoutBlockComments, extension);
            await WaitUntilTokenized(window.Page);
            var anchorToEnd = FindAnchorLines(withoutBlockComments, language)[0];
            List<KeystrokeMeasurements> measured = [];
            foreach (var (method, opened, closed, typing) in keystrokes) {
                var (openedToEnd, closedToEnd) =
                    await MeasureComments(window.Page, method, anchorToEnd, options.CommentCount);
                await LetTheWindowSettle(options);
                measured.Add(new KeystrokeMeasurements(
                    method,
                    typing[0],
                    typing[1],
                    typing[2],
                    opened,
                    closed,
                    openedToEnd,
                    closedToEnd
                ));
            }

            return new SampleMeasurements(
                language,
                open.TotalMilliseconds,
                opening.Total.TotalMilliseconds,
                opening.Reading.TotalMilliseconds,
                opening.Tokenizing.TotalMilliseconds,
                opening.Applying.TotalMilliseconds,
                fullLoad.TotalMilliseconds,
                tokenizedIn.TotalMilliseconds,
                measured,
                pageDown
            );
        } finally {
            window.Close(force: true);
        }
    }

    /// <summary>
    /// Times <see cref="LineTokenizer.Load"/> of the whole <paramref name="text"/>, after a load
    /// of a shorter sample has compiled the grammar's expressions, so every language is timed
    /// warm.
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

    /// <summary>
    /// Scrolls down by a screen <paramref name="count"/> times from the top, timing each until what
    /// came into view is colored.
    /// </summary>
    private static TimingSeries MeasurePageDown(EditorPage page, int count) {
        var editor = page.Editor;
        var coloring = page.Coloring;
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
    /// Types <paramref name="count"/> characters at the end of <paramref name="line"/> with
    /// <paramref name="method"/>, with the line at the top of the view, timing each, then puts the
    /// line back as it was, so the next series types on a line as long as this one did.
    /// </summary>
    private static TimingSeries MeasureTyping(EditorPage page, KeystrokeMethod method, int line, int count) {
        var editor = page.Editor;
        var (start, end) = GetLineBounds(editor.Value, line);
        var original = editor.Value[start..end];
        ShowLine(page, end);
        editor.SetSelection(end, end);

        List<(TimeSpan, ColoringTimes)> samples = new(count);
        for (var keystroke = 0; keystroke < count; keystroke++) {
            samples.Add(TimeKeystroke(page, method, TypedText[keystroke % TypedText.Length]));
        }

        editor.Replace(start, end + count, original);
        return TimingSeries.Of(samples);
    }

    /// <summary>
    /// <paramref name="count"/> times: types <c>/*</c> at the start of <paramref name="line"/> and
    /// <c>*/</c> at its end with <paramref name="method"/>, timing the keystroke that opens the
    /// comment and the one that closes it, then puts the line back as it was. After each, it waits
    /// until the controller has tokenized again, while idle, the lines after the view: the comment
    /// closed runs as far as it would after a pause in typing, to the end of the file in a sample
    /// without block comments.
    /// </summary>
    /// <exception cref="InvalidOperationException">The <c>/*</c> opened no comment.</exception>
    internal static async Task<(TimingSeries Opened, TimingSeries Closed)> MeasureComments(
        EditorPage page,
        KeystrokeMethod method,
        int line,
        int count
    ) {
        var editor = page.Editor;
        var (start, end) = GetLineBounds(editor.Value, line);
        var original = editor.Value[start..end];
        ShowLine(page, start);

        List<(TimeSpan, ColoringTimes)> opened = new(count);
        List<(TimeSpan, ColoringTimes)> closed = new(count);
        for (var comment = 0; comment < count; comment++) {
            editor.SetSelection(start, start);
            TimeKeystroke(page, method, '/');
            var opening = TimeKeystroke(page, method, '*');
            if (opening.Times.RetokenizedLineCount < 2) {
                throw new InvalidOperationException(
                    $"Typing /* at the start of line {line + 1} opened no comment: only that line was tokenized again."
                );
            }

            opened.Add(opening);
            await WaitUntilFullyTokenized(page);
            // The line has grown by the two characters typed at its start.
            editor.SetSelection(end + 2, end + 2);
            TimeKeystroke(page, method, '*');
            closed.Add(TimeKeystroke(page, method, '/'));
            // One edit puts the whole line back, and the state after it is as it was.
            editor.Replace(start, end + 4, original);
            await WaitUntilFullyTokenized(page);
        }

        return (TimingSeries.Of(opened), TimingSeries.Of(closed));
    }

    /// <summary>
    /// Types <paramref name="character"/> at the insertion point with <paramref name="method"/> and
    /// times it until the controller has colored it.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The controller hadn't colored the character when the keystroke returned.
    /// </exception>
    internal static (TimeSpan Total, ColoringTimes Times) TimeKeystroke(
        EditorPage page,
        KeystrokeMethod method,
        char character
    ) {
        var editor = page.Editor;
        var coloring = page.Coloring;
        var runsBefore = coloring.AppliedRunCount;
        var started = Stopwatch.GetTimestamp();
        switch (method) {
            case KeystrokeMethod.WriteText:
                editor.WriteText(character.ToString());
                break;
            case KeystrokeMethod.ReplaceSelection:
                NativeMethods.SendMessage(editor.NativeHandle, RichEdit.EmReplaceSel, 1, character.ToString());
                break;
            case KeystrokeMethod.CharMessage:
                NativeMethods.SendMessage(editor.NativeHandle, WindowMessage.WmChar, character, 1);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(method), method, null);
        }

        var total = Stopwatch.GetElapsedTime(started);
        // Text typed is always colored (its color isn't known), so a keystroke the controller
        // hadn't heard of yet would leave the count as it was.
        if (coloring.AppliedRunCount == runsBefore) {
            throw new InvalidOperationException(
                $"The character typed with {method} wasn't colored before the keystroke returned."
            );
        }

        return (total, coloring.LastColoring);
    }

    /// <summary>
    /// Scrolls the line holding <paramref name="position"/> to the top of the view and colors what
    /// came into view, untimed.
    /// </summary>
    private static void ShowLine(EditorPage page, int position) {
        page.Editor.ShowPosition(position);
        page.Coloring.ColorVisibleLines();
    }

    /// <summary>
    /// Waits until the controller has tokenized every line, and returns how long that took after
    /// loading.
    /// </summary>
    private static async Task<TimeSpan> WaitUntilTokenized(EditorPage page) {
        var coloring = page.Coloring;
        var started = Stopwatch.GetTimestamp();
        while (true) {
            if (coloring.LoadTokenizedIn is { } tokenizedIn) {
                return tokenizedIn;
            }

            if (Stopwatch.GetElapsedTime(started) > TokenizingTimeout) {
                throw new TimeoutException(
                    $"The lines weren't all tokenized within {TokenizingTimeout.TotalSeconds} seconds."
                );
            }

            // The controller tokenizes when the application is idle, which it is while this waits.
            await Task.Delay(1);
        }
    }

    /// <summary>
    /// Waits until the controller has tokenized every line again, after an edit that left the lines
    /// after the view to the idle time.
    /// </summary>
    private static async Task WaitUntilFullyTokenized(EditorPage page) {
        var started = Stopwatch.GetTimestamp();
        while (!page.Coloring.IsFullyTokenized) {
            if (Stopwatch.GetElapsedTime(started) > TokenizingTimeout) {
                throw new TimeoutException(
                    $"The lines weren't all tokenized again within {TokenizingTimeout.TotalSeconds} seconds."
                );
            }

            await Task.Delay(1);
        }
    }

    /// <summary>
    /// Lets the event loop run for <paramref name="options"/>' <see cref="MeasuringOptions.SettleTime"/>,
    /// at least a millisecond, so the window repaints and pending events are handled.
    /// </summary>
    private static Task LetTheWindowSettle(MeasuringOptions options) =>
        Task.Delay(options.SettleTime > TimeSpan.FromMilliseconds(1) ? options.SettleTime : TimeSpan.FromMilliseconds(1));

    /// <summary>
    /// The lines of <paramref name="text"/>, a <paramref name="language"/> sample, that start with
    /// its <see cref="GetCommentAnchor"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">No line does.</exception>
    internal static List<int> FindAnchorLines(string text, SampleLanguage language) {
        var anchor = GetCommentAnchor(language);
        var lines = FindLinesStartingWith(text, anchor);
        return lines.Count > 0
            ? lines
            : throw new InvalidOperationException($"The {language} sample has no line starting with \"{anchor}\".");
    }

    /// <summary>
    /// The lines of <paramref name="text"/>, counted from 0, that start with
    /// <paramref name="prefix"/>.
    /// </summary>
    internal static List<int> FindLinesStartingWith(string text, string prefix) {
        List<int> found = [];
        var line = 0;
        var start = 0;
        while (true) {
            if (String.CompareOrdinal(text, start, prefix, 0, prefix.Length) == 0) {
                found.Add(line);
            }

            var lineBreak = text.IndexOf(ControlText.LineBreak, start);
            if (lineBreak < 0) {
                return found;
            }

            start = lineBreak + 1;
            line++;
        }
    }

    /// <summary>
    /// Where <paramref name="line"/> of <paramref name="text"/> starts, and where it ends, before
    /// its line break.
    /// </summary>
    internal static (int Start, int End) GetLineBounds(string text, int line) {
        var start = 0;
        for (var current = 0; current < line; current++) {
            start = text.IndexOf(ControlText.LineBreak, start) + 1;
            if (start == 0) {
                throw new ArgumentOutOfRangeException(nameof(line), line, "The text has fewer lines.");
            }
        }

        var end = text.IndexOf(ControlText.LineBreak, start);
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
