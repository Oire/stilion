using Refractor;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// A prism registry with prism's built-in backends and four <see cref="RecordingBackend"/>s, none of
/// which makes a sound: a screen reader that takes speech only, one that takes speech and braille
/// (<c>Output</c>), a speech engine, and a screen reader that fails every call. What each was asked to
/// say lands in <see cref="Spoken"/>.
/// </summary>
internal sealed class RecordingBackends: IDisposable {
    private readonly Lock gate = new();
    private readonly List<RecordedSpeech> spoken = [];

    public RecordingBackends() {
        using RegistryBuilder builder = new();
        ScreenReader = Add(builder, "Recording screen reader", BackendFeatures.IsScreenReader, fails: false);
        BrailleScreenReader = Add(
            builder,
            "Recording braille screen reader",
            BackendFeatures.IsScreenReader | BackendFeatures.Output,
            fails: false
        );
        SpeechEngine = Add(builder, "Recording speech engine", BackendFeatures.IsSpeechEngine, fails: false);
        FailingScreenReader = Add(builder, "Failing screen reader", BackendFeatures.IsScreenReader, fails: true);
        Registry = builder.Freeze();
    }

    /// <summary>The registry to start prism with.</summary>
    public Registry Registry { get; }

    /// <summary>A screen reader taking speech only.</summary>
    public BackendId ScreenReader { get; }

    /// <summary>A screen reader taking speech and braille together, through <c>Output</c>.</summary>
    public BackendId BrailleScreenReader { get; }

    /// <summary>A speech engine, which an announcer must never speak through.</summary>
    public BackendId SpeechEngine { get; }

    /// <summary>A screen reader whose every call fails.</summary>
    public BackendId FailingScreenReader { get; }

    /// <summary>Every call made to the recording backends so far, oldest first.</summary>
    public IReadOnlyList<RecordedSpeech> Spoken {
        get {
            lock (gate) {
                return [.. spoken];
            }
        }
    }

    public void Dispose() => Registry.Dispose();

    private BackendId Add(RegistryBuilder builder, string name, BackendFeatures kind, bool fails) =>
        builder.AddBackend(
            name,
            priority: 0,
            BackendFeatures.Speak | BackendFeatures.RequiresExplicitSelection | kind,
            () => new RecordingBackend(name, fails, Record)
        );

    private void Record(RecordedSpeech speech) {
        lock (gate) {
            spoken.Add(speech);
        }
    }
}
