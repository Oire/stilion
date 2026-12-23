using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Measuring;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using WxKit;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion.Tests.Measuring;

/// <summary>
/// A short measurement run, on the GUI thread as inside <c>Application.Run</c> in the app: one
/// language, every way of typing, a short sample and a few keystrokes, so it fits in a test.
/// </summary>
/// <remarks>
/// The tests check that the measurer runs and writes what it should, never how fast anything is: a
/// run's time is all work, and a busy machine took the earlier, longer short run past
/// <see cref="Gui.Timeout"/>. The run waits a millisecond between series, not the 50 ms of a real one.
/// </remarks>
public sealed class ColoringMeasurerTests: IDisposable {
    private const int LineCount = 150;

    private static readonly MeasuringOptions ShortRun = new(
        [SampleLanguage.CSharp],
        Enum.GetValues<KeystrokeMethod>(),
        LineCount,
        KeystrokeCount: 3,
        CommentCount: 1,
        PageDownCount: 2
    ) {
        SettleTime = TimeSpan.Zero,
    };

    /// <summary>A folder of this test's own, so the real failure file in %TEMP% is never touched.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "ColoringMeasurerTests",
        Guid.NewGuid().ToString("N")
    );

    public ColoringMeasurerTests() => Directory.CreateDirectory(folder);

    private string FailureFile => Path.Combine(folder, CommandLine.MeasureColoringFailureFileName);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task AShortRunWritesEveryMeasurementAndRoundTrips() {
        var output = Path.Combine(folder, "out", "measurements.json");

        var exitCode = await Gui.Run(() => ColoringMeasurer.RunAsync(ShortRun, output, FailureFile));

        exitCode.Should().Be(ExitCode.Success, File.Exists(FailureFile) ? File.ReadAllText(FailureFile) : "");
        File.Exists(FailureFile).Should().BeFalse();
        var json = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        using (var document = JsonDocument.Parse(json)) {
            ShouldBeFilled(document.RootElement, "measurements");
        }

        var measurements = ColoringMeasurer.FromJson(json);
        ColoringMeasurer.ToJson(measurements).Should().Be(json, "the JSON round-trips through MeasurementsJsonContext");
        measurements.IsNativeAot.Should().BeFalse("the tests run under the JIT");
        measurements.LineCount.Should().Be(LineCount);
        var sample = measurements.Samples.Should().ContainSingle().Subject;
        sample.Language.Should().Be(SampleLanguage.CSharp);
        sample.OpenToVisibleColoredMs.Should().BePositive();
        sample.OpenControllerMs.Should().BePositive().And.BeLessThanOrEqualTo(sample.OpenToVisibleColoredMs);
        (sample.OpenReadingMs + sample.OpenTokenizingMs + sample.OpenApplyingMs).Should().BeLessThanOrEqualTo(
            sample.OpenControllerMs,
            "the parts are inside the controller's time"
        );
        sample.OpenTokenizingMs.Should().BePositive("opening tokenizes the lines in view");
        sample.OpenApplyingMs.Should().BePositive("opening colors the lines in view");
        sample.FullLoadMs.Should().BePositive();
        sample.OpenToFullyTokenizedMs.Should().BePositive();
        sample.Keystrokes.Select(keystrokes => keystrokes.Method).Should().Equal(Enum.GetValues<KeystrokeMethod>());
        var anchor = ColoringMeasurer.FindLinesStartingWith(
            ColoringMeasurer.WithoutBlockComments(SampleSources.Build(SampleLanguage.CSharp, LineCount)),
            ColoringMeasurer.GetCommentAnchor(SampleLanguage.CSharp)
        )[0];
        foreach (var keystrokes in sample.Keystrokes) {
            TimingSeries[] typings = [keystrokes.TypingAtStart, keystrokes.TypingInMiddle, keystrokes.TypingAtEnd];
            foreach (var typing in typings) {
                typing.Count.Should().Be(ShortRun.KeystrokeCount);
                typing.TotalMs.P50.Should().BePositive();
                typing.ControllerMs.P50.Should().BePositive();
                typing.ControllerMs.Max.Should().BeLessThanOrEqualTo(
                    typing.TotalMs.Max,
                    "the controller's part is inside the keystroke's time"
                );
                typing.RunsSet.P50.Should().Be(1, "a typed character is colored, and nothing else");
                typing.LinesRetokenized.Max.Should().Be(1, "typing a word changes no state");
            }

            keystrokes.CommentOpened.Count.Should().Be(ShortRun.CommentCount);
            keystrokes.CommentOpened.LinesRetokenized.P50.Should().BeGreaterThan(1, "the comment runs to the next */");
            keystrokes.CommentOpened.LinesRetokenized.Max.Should().BeLessThan(LineCount / 2);
            // The comment runs to the end, and closing it restores every line after it, but only the
            // lines through the view are tokenized again at once, the rest when idle.
            keystrokes.CommentOpenedToEnd.LinesRetokenized.P50.Should().BeInRange(2, LineCount - anchor - 1);
            keystrokes.CommentClosedToEnd.LinesRetokenized.P50
                .Should().Be(keystrokes.CommentOpenedToEnd.LinesRetokenized.P50, "the same lines are in view");
        }

        sample.PageDown.Count.Should().Be(ShortRun.PageDownCount);
        sample.PageDown.RunsSet.Max.Should().BePositive("scrolling brings lines to color into the margin");
        sample.PageDown.ReadingMs.Max.Should().Be(0, "scrolling reads no text");
    }

    [Fact]
    public void ARealRunSettlesFiftyMillisecondsBetweenSeries() {
        MeasuringOptions.Budgets.SettleTime.Should().Be(TimeSpan.FromMilliseconds(50));
        MeasuringOptions.Budgets.LineCount.Should().Be(5_000);
    }

    [Fact]
    public async Task FailsWithoutAnOutputFile() {
        var exitCode = await Gui.Run(() => ColoringMeasurer.RunAsync(ShortRun, null, FailureFile));

        exitCode.Should().Be(ExitCode.Error);
        File.ReadAllText(FailureFile).Should().Contain("--out");
    }

    [Fact]
    public async Task DeletesAStaleFailureFile() {
        File.WriteAllText(FailureFile, "stale");
        var output = Path.Combine(folder, "measurements.json");
        MeasuringOptions tiny = ShortRun with {
            LineCount = 120,
            KeystrokeCount = 1,
            CommentCount = 1,
            PageDownCount = 1,
        };

        var exitCode = await Gui.Run(() => ColoringMeasurer.RunAsync(tiny, output, FailureFile));

        exitCode.Should().Be(ExitCode.Success, File.Exists(FailureFile) ? File.ReadAllText(FailureFile) : "");
        File.Exists(FailureFile).Should().BeFalse();
    }

    // The last sample closes its window before the measurements are written: in the app, with no
    // window left, wxWidgets would end the event loop while the writing waits, and the run with
    // it. The harness's own hidden frame hides that, so the measurer's window is looked for by name.
    [Fact]
    public async Task KeepsAWindowOpenWhileWritingTheMeasurementsAndClosesItAfter() {
        var output = Path.Combine(folder, "measurements.json");
        MeasuringOptions tiny = ShortRun with {
            LineCount = 120,
            KeystrokeCount = 1,
            CommentCount = 1,
            PageDownCount = 1,
        };
        List<bool> keptOpen = [];

        var exitCode = await Gui.Run(async () => {
            var result = await ColoringMeasurer.RunAsync(tiny, output, FailureFile, async (path, text) => {
                // Long enough for the idle time in which wxWidgets destroys a closed window.
                await Task.Delay(100);
                keptOpen.Add(Window.FindWindowByName(ColoringMeasurer.KeeperName, null) is not null);
                await File.WriteAllTextAsync(path, text);
            });
            await Gui.WaitUntil(() => Window.FindWindowByName(ColoringMeasurer.KeeperName, null) is null);
            return result;
        });

        exitCode.Should().Be(ExitCode.Success, File.Exists(FailureFile) ? File.ReadAllText(FailureFile) : "");
        keptOpen.Should().Equal([true], "a window was kept open while the measurements were written");
        File.Exists(output).Should().BeTrue();
    }

    [Fact]
    public async Task KeepsAWindowOpenWhileWritingAFailure() {
        List<bool> keptOpen = [];

        var exitCode = await Gui.Run(async () => {
            var result = await ColoringMeasurer.RunAsync(ShortRun, null, FailureFile, async (path, text) => {
                await Task.Delay(100);
                keptOpen.Add(Window.FindWindowByName(ColoringMeasurer.KeeperName, null) is not null);
                await File.WriteAllTextAsync(path, text);
            });
            await Gui.WaitUntil(() => Window.FindWindowByName(ColoringMeasurer.KeeperName, null) is null);
            return result;
        });

        exitCode.Should().Be(ExitCode.Error);
        keptOpen.Should().Equal([true], "a window was kept open while the failure was written");
        File.ReadAllText(FailureFile).Should().Contain("--out");
    }

    [Fact]
    public async Task RejectsAMissingWriter() {
        var run = () => Gui.Run(() => ColoringMeasurer.RunAsync(ShortRun, null, FailureFile, null!));

        await run.Should().ThrowAsync<ArgumentNullException>().WithParameterName("write");
    }

    [Theory]
    [InlineData(nameof(SampleLanguage.CSharp))]
    [InlineData(nameof(SampleLanguage.Php))]
    [InlineData(nameof(SampleLanguage.Cpp))]
    [InlineData(nameof(SampleLanguage.JavaScript))]
    public void FindsTheCommentLineNearTheTopInTheMiddleAndNearTheEnd(string languageName) {
        var language = Enum.Parse<SampleLanguage>(languageName);
        var text = SampleSources.Build(language, MeasuringOptions.Budgets.LineCount);

        var lines = ColoringMeasurer.FindLinesStartingWith(text, ColoringMeasurer.GetCommentAnchor(language));

        lines[0].Should().BeLessThan(20, "near the top");
        lines.Should().Contain(line => line >= 2_500 && line < 2_600, "one in the middle");
        lines[^1].Should().BeGreaterThan(MeasuringOptions.Budgets.LineCount - 110, "one in the last block");
        ColoringMeasurer.FindAnchorLines(ColoringMeasurer.WithoutBlockComments(text), language)
            .Should().Equal(lines);
    }

    [Fact]
    public void FindsLineBounds() {
        ColoringMeasurer.GetLineBounds("ab\ncde\n", 0).Should().Be((0, 2));
        ColoringMeasurer.GetLineBounds("ab\ncde\n", 1).Should().Be((3, 6));
        ColoringMeasurer.GetLineBounds("ab\ncde\n", 2).Should().Be((7, 7));
        ((Action)(() => ColoringMeasurer.GetLineBounds("ab", 1))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(nameof(MeasuringOptions.LineCount))]
    [InlineData(nameof(MeasuringOptions.KeystrokeCount))]
    [InlineData(nameof(MeasuringOptions.CommentCount))]
    [InlineData(nameof(MeasuringOptions.PageDownCount))]
    public async Task RejectsOptionsThatMeasureNothing(string count) {
        var options = count switch {
            nameof(MeasuringOptions.LineCount) => ShortRun with { LineCount = 0 },
            nameof(MeasuringOptions.KeystrokeCount) => ShortRun with { KeystrokeCount = 0 },
            nameof(MeasuringOptions.CommentCount) => ShortRun with { CommentCount = 0 },
            _ => ShortRun with { PageDownCount = 0 },
        };

        Func<Task> run = () => ColoringMeasurer.MeasureAsync(options);

        (await run.Should().ThrowAsync<ArgumentOutOfRangeException>()).Which.Message.Should().Contain(count);
    }

    [Fact]
    public void RejectsASampleWithNoLineToTypeTheCommentOn() {
        var find = () => ColoringMeasurer.FindAnchorLines("using System;\nclass Sample {}", SampleLanguage.CSharp);

        find.Should().Throw<InvalidOperationException>().WithMessage("*CSharp*no line starting with \"namespace \"*");
    }

    // A /* that opens no comment (here, typed inside a verbatim string) would time a keystroke
    // that changes nothing; the measurer says so rather than record it.
    [Fact]
    public Task FailsWhenTheCommentOpensNoComment() => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        try {
            window.ShowWithoutActivating();
            window.ShowText("class Sample {\n    string text = @\"\nnamespace inside\n\";\n}", ".cs");

            var measure = () => ColoringMeasurer.MeasureComments(window.Page, KeystrokeMethod.CharMessage, 2, 1);

            (await measure.Should().ThrowAsync<InvalidOperationException>())
                .WithMessage("*line 3 opened no comment*");
        } finally {
            window.Destroy();
        }
    });

    // A keystroke the controller doesn't color before it returns can't be timed to its color.
    [Fact]
    public Task FailsWhenAKeystrokeIsNotColoredBeforeItReturns() => Gui.Run(() => {
        var window = MainWindowBuilder.Build();
        try {
            window.ShowWithoutActivating();
            window.ShowText("class Sample {}", ".cs");
            window.Coloring.Dispose();

            var time = () => ColoringMeasurer.TimeKeystroke(window.Page, KeystrokeMethod.WriteText, 'x');

            time.Should().Throw<InvalidOperationException>().WithMessage("*WriteText wasn't colored*");
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public async Task RejectsKeystrokesWithNoWayOfTyping() {
        Func<Task> none = () => ColoringMeasurer.MeasureAsync(ShortRun with { KeystrokeMethods = [] });
        Func<Task> undefined = () =>
            ColoringMeasurer.MeasureAsync(ShortRun with { KeystrokeMethods = [(KeystrokeMethod)99] });

        await none.Should().ThrowAsync<ArgumentOutOfRangeException>();
        await undefined.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TakesPercentilesByNearestRank() {
        var percentiles = Percentiles.Of(Enumerable.Range(1, 100).Select(value => (double)value).Reverse());

        percentiles.Should().Be(new Percentiles(50, 95, 100));
        Percentiles.Of([7]).Should().Be(new Percentiles(7, 7, 7));
        Percentiles.Of([1, 2, 3]).Should().Be(new Percentiles(2, 3, 3));
        ((Action)(() => Percentiles.Of([]))).Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// Every value in <paramref name="element"/> is there: no null, no empty text or list, no
    /// negative number.
    /// </summary>
    private static void ShouldBeFilled(JsonElement element, string path) {
        switch (element.ValueKind) {
            case JsonValueKind.Object:
                element.EnumerateObject().Should().NotBeEmpty(path);
                foreach (var property in element.EnumerateObject()) {
                    ShouldBeFilled(property.Value, $"{path}.{property.Name}");
                }

                break;
            case JsonValueKind.Array:
                element.GetArrayLength().Should().BePositive(path);
                foreach (var item in element.EnumerateArray()) {
                    ShouldBeFilled(item, $"{path}[]");
                }

                break;
            case JsonValueKind.String:
                element.GetString().Should().NotBeNullOrWhiteSpace(path);
                break;
            case JsonValueKind.Number:
                element.GetDouble().Should().BeGreaterThanOrEqualTo(0, path);
                break;
            case JsonValueKind.True or JsonValueKind.False:
                break;
            default:
                throw new InvalidOperationException($"{path} is {element.ValueKind}.");
        }
    }
}
