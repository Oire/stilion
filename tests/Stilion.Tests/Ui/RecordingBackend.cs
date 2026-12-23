using Refractor;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// A prism backend written for tests: it records what it's asked to say, and says nothing, or fails
/// every time. It's registered with <see cref="BackendFeatures.RequiresExplicitSelection"/>, so prism
/// creates it only when asked for by id, never in place of the real screen reader.
/// </summary>
internal sealed class RecordingBackend: CustomBackend {
    private readonly string name;
    private readonly bool fails;
    private readonly Action<RecordedSpeech> record;

    /// <param name="name">The name it's registered under.</param>
    /// <param name="fails">Whether every call fails, as a screen reader that stopped answering.</param>
    /// <param name="record">Where each call goes, failed ones included.</param>
    public RecordingBackend(string name, bool fails, Action<RecordedSpeech> record) {
        this.name = name;
        this.fails = fails;
        this.record = record;
    }

    public override void Speak(string text, bool interrupt) => Take(nameof(Speak), text, interrupt);

    public override void Output(string text, bool interrupt) => Take(nameof(Output), text, interrupt);

    private void Take(string method, string text, bool interrupt) {
        record(new RecordedSpeech(name, method, text, interrupt));
        if (fails) {
            throw new PrismException(PrismError.SpeakFailure);
        }
    }
}
