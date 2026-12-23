using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// The background check: never as Stilion starts, once a day however often it's started, sooner after a failure, and
/// not at all without a key or when the user turned it off.
/// </summary>
public sealed class UpdateSchedulerTests: IDisposable {
    private readonly string root = Path.Combine(Path.GetTempPath(), "Stilion.Tests", "schedule-" + Guid.NewGuid().ToString("N"));
    private readonly AppFolders folders;
    private readonly FakeUpdateService updates = new();
    private readonly ManualClock clock = new();
    private bool isWanted = true;
    private bool works = true;
    private Exception? failure;
    private int checks;

    public UpdateSchedulerTests() => folders = new AppFolders(root, root);

    private string LastCheckFile => Path.Combine(folders.Updates, UpdateScheduler.LastCheckFileName);

    public void Dispose() {
        if (Directory.Exists(root)) {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Runs <paramref name="body"/> with a scheduler started just now, and what makes its time pass.</summary>
    private Task WithScheduler(Func<ManualDelayTimer, Func<Task>, Task> body) => Gui.Run(async () => {
        ManualDelayTimer timer = new();
        using UpdateScheduler scheduler = new(updates, () => {
            checks++;
            return failure is null ? Task.FromResult(works) : throw failure;
        }, () => isWanted, folders, timer, clock);
        scheduler.Start();
        await body(timer, async () => {
            var starts = timer.Starts;
            timer.Fire().Should().BeTrue();
            await Gui.WaitUntil(() => timer.Starts > starts);
        });
    });

    [Fact]
    public Task TheFirstCheckComesAWhileAfterTheStart() => WithScheduler(async (timer, wait) => {
        timer.LastDelay.Should().Be(UpdateScheduler.FirstDelay).And.BeGreaterThan(TimeSpan.FromSeconds(10));
        checks.Should().Be(0);
        updates.Cleanings.Should().Be(0);

        await wait();

        checks.Should().Be(1);
        updates.Cleanings.Should().Be(1);
        timer.LastDelay.Should().Be(UpdateScheduler.Tick);
    });

    [Fact]
    public async Task ItChecksOnceADayHoweverOftenStilionStarts() {
        await WithScheduler(async (_, wait) => {
            await wait();
            clock.Now += TimeSpan.FromHours(23);
            await wait();
            checks.Should().Be(1);
        });

        await WithScheduler(async (_, wait) => {
            await wait();
            checks.Should().Be(1, "it was started again the same day");
            clock.Now += TimeSpan.FromHours(1);
            await wait();
            checks.Should().Be(2);
        });
    }

    [Fact]
    public Task AFailedCheckIsTriedAgainTheSameDayButNotAtOnce() => WithScheduler(async (_, wait) => {
        works = false;
        await wait();
        File.Exists(LastCheckFile).Should().BeFalse();

        clock.Now += TimeSpan.FromHours(1);
        await wait();
        checks.Should().Be(1);

        clock.Now += TimeSpan.FromHours(3);
        await wait();
        checks.Should().Be(2);
    });

    [Fact]
    public Task ACheckThatThrowsIsTriedAgainAtTheNextTick() => WithScheduler(async (timer, wait) => {
        failure = new InvalidOperationException("It broke.");
        await wait();
        checks.Should().Be(1);
        timer.IsRunning.Should().BeTrue();
        timer.LastDelay.Should().Be(UpdateScheduler.Tick);
        File.Exists(LastCheckFile).Should().BeFalse();

        failure = null;
        await wait();
        checks.Should().Be(2);
    });

    [Fact]
    public Task WithoutItsFileItStillChecksOnceADay() => WithScheduler(async (timer, wait) => {
        // A folder where the file goes: it can be neither read nor written.
        Directory.CreateDirectory(LastCheckFile);

        await wait();
        checks.Should().Be(1);
        timer.IsRunning.Should().BeTrue();
        clock.Now += TimeSpan.FromHours(23);
        await wait();
        checks.Should().Be(1);
        clock.Now += TimeSpan.FromHours(1);
        await wait();
        checks.Should().Be(2);
    });

    [Fact]
    public Task TurnedOffItChecksNothingUntilItsTurnedOn() => WithScheduler(async (_, wait) => {
        isWanted = false;
        await wait();
        checks.Should().Be(0);

        isWanted = true;
        await wait();
        checks.Should().Be(1);
    });

    [Theory]
    [InlineData("not a time")]
    [InlineData("2031-01-01T00:00:00.0000000+00:00")]
    public Task ALastCheckThatMakesNoSenseIsNone(string text) => WithScheduler(async (_, wait) => {
        File.WriteAllText(LastCheckFile, text);

        await wait();

        checks.Should().Be(1);
    });

    [Fact]
    public Task WithoutAKeyItNeverStarts() {
        updates.CanCheck = false;
        return WithScheduler((timer, _) => {
            timer.IsRunning.Should().BeFalse();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task OnceDisposedItNeitherStartsNorGoesOn() => Gui.Run(async () => {
        ManualDelayTimer timer = new();
        TaskCompletionSource<bool> check = new();
        UpdateScheduler scheduler = new(updates, () => {
            checks++;
            return check.Task;
        }, static () => true, folders, timer, clock);
        scheduler.Start();
        timer.Fire();
        await Gui.WaitUntil(() => checks == 1);

        scheduler.Dispose();
        check.SetResult(true);
        await Task.Delay(50);
        scheduler.Start();

        timer.Starts.Should().Be(1);
        timer.IsDisposed.Should().BeTrue();
    });
}
