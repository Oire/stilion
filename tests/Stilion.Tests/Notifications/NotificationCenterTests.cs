using AwesomeAssertions;
using Oire.Stilion.Notifications;

namespace Oire.Stilion.Tests.Notifications;

/// <summary>
/// The app's notifications: listed newest first, each window its own and those of none; replaced by key;
/// dismissed, one or all; and told once, announced or, while another application is in use, in a Windows
/// notification.
/// </summary>
public sealed class NotificationCenterTests {
    private readonly FakeToastPresenter toasts = new();
    private readonly FakeNotificationWindow window = new();
    private bool wantsToasts = true;
    private bool isAppActive = true;

    /// <summary>A center with <see cref="window"/>, which counts its changes in the function returned.</summary>
    private NotificationCenter Create(out Func<int> countChanges) {
        NotificationCenter center = new(toasts, () => wantsToasts) { IsAppActive = () => isAppActive };
        center.Add(window);
        var changes = 0;
        center.Changed += (_, _) => changes++;
        countChanges = () => changes;
        return center;
    }

    private NotificationCenter Create() => Create(out _);

    private static Notification Named(string message, string? key = null, INotificationWindow? window = null) =>
        new() { Message = message, Key = key, Window = window };

    [Fact]
    public void ListsANotificationFirstAndAnnouncesItsSentenceOnce() {
        var center = Create(out var countChanges);
        var first = Named("First.");
        var second = Named("Second.");

        center.Post(first);
        center.Post(second);

        center.For(window).Should().Equal(second, first);
        window.Announcer.Messages.Should().Equal("First.", "Second.");
        toasts.Messages.Should().BeEmpty("Stilion is in use");
        countChanges().Should().Be(2);
    }

    [Fact]
    public void ReplacesTheOneWithItsKeyAndTellsTheNewOne() {
        var center = Create(out var countChanges);
        var other = Named("Other.", "other");
        center.Post(Named("Reconnecting to Ubuntu.", "ubuntu"));
        center.Post(other);

        var reconnected = Named("Reconnected to Ubuntu.", "ubuntu");
        center.Post(reconnected);

        center.For(window).Should().Equal(reconnected, other);
        window.Announcer.Messages.Should().Equal("Reconnecting to Ubuntu.", "Other.", "Reconnected to Ubuntu.");
        countChanges().Should().Be(3, "replacing is one change");
    }

    [Fact]
    public void ReplacesNothingWithoutAKeyNorInAnotherWindow() {
        var center = Create();
        FakeNotificationWindow another = new();
        center.Add(another);
        center.Post(Named("Same."));
        center.Post(Named("Same."));
        center.Post(Named("Key.", "key", window));
        center.Post(Named("Key.", "key", another));

        center.For(window).Should().HaveCount(3);
        center.For(another).Should().HaveCount(3);
    }

    [Fact]
    public void AWindowsNotificationIsListedThereAloneAndGoesWithIt() {
        var center = Create(out var countChanges);
        FakeNotificationWindow another = new();
        center.Add(another);
        var own = Named("Own.", window: another);
        var shared = Named("Shared.");
        center.Post(own);
        center.Post(shared);

        center.For(window).Should().Equal(shared);
        center.For(another).Should().Equal(shared, own);

        center.Remove(another);

        center.For(window).Should().Equal(shared);
        center.For(another).Should().Equal(shared);
        countChanges().Should().Be(3);

        center.Post(Named("Late.", window: another));
        countChanges().Should().Be(3, "nothing would list it");
        window.Announcer.Messages.Should().NotContain("Late.");
    }

    [Fact]
    public void AnnouncesInTheWindowActiveLast() {
        var center = Create();
        FakeNotificationWindow another = new();
        center.Add(another);

        center.NoteActive(window);
        center.Post(Named("One.", window: another));
        center.NoteActive(another);
        center.Post(Named("Two."));
        center.Remove(another);
        center.Post(Named("Three."));

        window.Announcer.Messages.Should().Equal("One.", "Three.");
        another.Announcer.Messages.Should().Equal("Two.");
    }

    [Fact]
    public void DismissesOneOrAllSilently() {
        var center = Create(out var countChanges);
        FakeNotificationWindow another = new();
        center.Add(another);
        var first = Named("First.");
        var foreign = Named("Foreign.", window: another);
        center.Post(first);
        center.Post(Named("Second."));
        center.Post(Named("Third.", window: window));
        center.Post(foreign);
        var before = countChanges();

        center.Dismiss(first);
        center.For(window).Select(notification => notification.Message).Should().Equal("Third.", "Second.");
        center.Dismiss(first);
        countChanges().Should().Be(before + 1, "it was gone already");

        center.Clear(window);
        center.For(window).Should().BeEmpty();
        center.For(another).Should().Equal([foreign], "another window's own notifications aren't this one's to clear");
        center.Clear(window);
        countChanges().Should().Be(before + 2);
        window.Announcer.Messages.Concat(another.Announcer.Messages).Should().HaveCount(4, "only posting says anything");
    }

    [Fact]
    public void WithAnotherApplicationInUseAToastTakesTheAnnouncementsPlace() {
        var center = Create(out var countChanges);
        isAppActive = false;
        Notification failed = new() { Message = "Failed.", Severity = NotificationSeverity.Error };

        center.Post(failed);

        toasts.Messages.Should().Equal("Failed.");
        toasts.LastSeverity.Should().Be(NotificationSeverity.Error);
        window.Announcer.Messages.Should().BeEmpty("the screen reader reads the toast itself");
        center.For(window).Should().Equal(failed);
        countChanges().Should().Be(1);
    }

    [Fact]
    public void WhatTheListReadsIsntAnnouncedTooWhileStilionIsInUse() {
        var center = Create();
        var read = Named("Read.");
        window.Read = read;

        center.Post(read);
        window.Announcer.Messages.Should().BeEmpty();

        isAppActive = false;
        center.Post(read);
        toasts.Messages.Should().Equal(["Read."], "the screen reader is in another application");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ItIsAnnouncedAloneWhenToastsAreOffOrDontWork(bool isWanted, bool works) {
        var center = Create();
        isAppActive = false;
        wantsToasts = isWanted;
        toasts.Works = works;

        center.Post(Named("Told."));

        toasts.Messages.Should().BeEmpty();
        window.Announcer.Messages.Should().Equal("Told.");
    }

    [Fact]
    public void WithNoPresenterItIsAnnouncedWhateverIsInUse() {
        NotificationCenter center = new() { IsAppActive = static () => false };
        center.Add(window);

        center.Post(Named("Told."));

        window.Announcer.Messages.Should().Equal("Told.");
    }

    [Fact]
    public void ActivatingAToastShowsItsNotificationInItsWindowOrTheOneActiveLast() {
        var center = Create();
        FakeNotificationWindow another = new();
        center.Add(another);
        isAppActive = false;
        var own = Named("Own.", window: window);
        var shared = Named("Shared.");
        var ofAnother = Named("Of another.", window: another);
        center.Post(own);
        center.Post(shared);
        center.Post(ofAnother);

        toasts.Activate(0);
        toasts.Activate(1);
        window.Shown.Should().Equal(own);
        another.Shown.Should().Equal(shared);

        center.Remove(another);
        toasts.Activate(2);
        window.Shown.Should().Equal([own, ofAnother], "its window is gone, so the one left comes forward");

        center.Remove(window);
        FluentActions.Invoking(() => toasts.Activate(0)).Should().NotThrow("there is no window left");
    }

    [Fact]
    public void AnActionNeedsAMnemonic() {
        FluentActions.Invoking(() => new NotificationAction("Install", () => { })).Should().Throw<ArgumentException>();
        new NotificationAction("&Install", () => { }).Dismisses.Should().BeTrue();
    }
}
