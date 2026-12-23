namespace Oire.Stilion.Tests.Accessibility;

/// <summary>A UI Automation event <see cref="UiaEventRecorder"/> recorded.</summary>
/// <param name="Name">The event, as the managed client names it, such as <c>TextPattern.TextChangedEvent</c>.</param>
/// <param name="ArrivedAt">When it arrived, as a <see cref="System.Diagnostics.Stopwatch"/> timestamp.</param>
internal sealed record RecordedUiaEvent(string Name, long ArrivedAt) {
    /// <summary>The event's name, for messages.</summary>
    public override string ToString() => Name;
}
