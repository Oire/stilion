namespace Oire.Punctum.Tests.Ui;

/// <summary>What a <see cref="RecordingBackend"/> was asked to say.</summary>
/// <param name="Backend">The backend's name, as registered with prism.</param>
/// <param name="Method">The backend operation: <c>Speak</c>, or <c>Output</c> for speech and braille.</param>
/// <param name="Text">The text.</param>
/// <param name="Interrupt">Whether it was to cut off what was being said.</param>
internal sealed record RecordedSpeech(string Backend, string Method, string Text, bool Interrupt);
