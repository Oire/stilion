using AwesomeAssertions;
using Oire.Stilion.Ui.Dialogs;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>The yes-or-no question: Windows' own dialog, which Escape answers no.</summary>
public sealed class QuestionDialogTests {
    private static Task<bool> AskPressing(int key, bool isNoDefault) => Gui.Run(async () => {
        Frame frame = new(null, nameof(QuestionDialogTests));
        try {
            frame.ShowWithoutActivating();
            var press = DialogCloser.PressWhenShown(key, TimeSpan.FromSeconds(5));

            var answer = QuestionDialog.Ask(
                frame,
                new Question("notes.bin looks like a binary file. Open it anyway?", "&Open", "Do&n't Open", isNoDefault)
            );

            (await press).Should().BeTrue("the question was shown");
            return answer;
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public async Task EscapeAnswersNo() => (await AskPressing(KeyPresser.Escape, isNoDefault: false)).Should().BeFalse();

    [Fact]
    public async Task EnterAnswersYesUnlessNoIsTheDefault() {
        (await AskPressing(KeyPresser.Return, isNoDefault: false)).Should().BeTrue();
        (await AskPressing(KeyPresser.Return, isNoDefault: true)).Should().BeFalse();
    }
}
