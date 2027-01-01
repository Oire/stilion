using System.Diagnostics;
using AwesomeAssertions;
using Oire.Stilion.Ui.Panes;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>Long work in short turns: when a turn ends, what comes between two, and when they stop.</summary>
public sealed class TurnRunnerTests {
    [Fact]
    public void ATurnEndsWithItsTimeOrWithItsWork() {
        var steps = 0;
        TurnRunner.RunFor(() => ++steps < 5).Should().BeFalse("nothing was left");
        steps.Should().Be(5);

        // One step longer than a turn is the only one of its turn.
        steps = 0;
        TurnRunner.RunFor(() => {
            steps++;
            Thread.Sleep(2 * TurnRunner.TurnLength);
            return true;
        }).Should().BeTrue();
        steps.Should().Be(1);

        var started = Stopwatch.GetTimestamp();
        TurnRunner.RunFor(static () => true).Should().BeTrue();
        Stopwatch.GetElapsedTime(started).Should().BeGreaterThanOrEqualTo(TurnRunner.TurnLength);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task OtherWorkComesBetweenTheTurns(bool isNow) => Gui.Run(async () => {
        List<string> done = [];
        var turns = 0;
        TurnRunner runner = new(() => {
            done.Add("turn");
            // As a key pressed meanwhile.
            Application.Post(() => done.Add("other"));
            return ++turns < 3;
        });

        runner.Start(isNow);
        runner.IsRunning.Should().BeTrue();
        turns.Should().Be(isNow ? 1 : 0);
        // Under way already: nothing starts beside it.
        runner.Start(isNow: true);
        turns.Should().Be(isNow ? 1 : 0);
        await Gui.WaitUntil(() => done.Count == 6);

        runner.IsRunning.Should().BeFalse();
        done.Should().Equal("turn", "other", "turn", "other", "turn", "other");
        runner.Start(isNow: true);
        turns.Should().Be(4, "it can start again");
        runner.IsRunning.Should().BeFalse();
    });
}
