using AwesomeAssertions;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;
using NativeMethods = Oire.Stilion.Tests.Ui.NativeMethods;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// In Hebrew every window is laid out right to left, but for the editor and the fields that hold code, names,
/// patterns or positions, which stay left to right as in English.
/// </summary>
public sealed class TextDirectionTests {
    private static readonly Size WindowSize = new(800, 600);

    [Fact]
    public Task TheLanguageGivesTheDirection() => Gui.Run(() => {
        using (new InterfaceLanguageScope("he")) {
            Application.LayoutDirection.Should().Be(LayoutDirection.RightToLeft);
        }

        using InterfaceLanguageScope english = new(InterfaceLanguages.English);
        Application.LayoutDirection.Should().Be(LayoutDirection.LeftToRight);
    });

    [Theory]
    [InlineData("en")]
    [InlineData("he")]
    public Task EveryWindowFollowsTheLanguage(string language) => Gui.Run(() => {
        using var scope = ScopeOf(language);
        var expected = language == "he" ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;
        List<string> others = [];

        void Check(string name, TopLevelWindow window) {
            window.LayoutDirection.Should().Be(expected, name);
            // Fields are checked below: wxWidgets doesn't know a RichEdit's direction.
            others.AddRange(WindowCatalog.Visible(window)
                .Where(control => control is not TextCtrl && control.LayoutDirection != expected)
                .Select(control => $"{name}: {control.GetType().Name} {control.Label}"));
        }

        WindowCatalog.WithMainWindow(window => Check("Main window", window));
        WindowCatalog.WithSearchPage(window => Check("Search page", window));
        WindowCatalog.WithDialogs(Check);

        others.Should().BeEmpty();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("he")]
    public Task WhatHoldsCodeNamesOrPatternsStaysLeftToRight(string language) => Gui.Run(() => {
        using var scope = ScopeOf(language);

        WindowCatalog.WithDialogs((name, dialog) => {
            TextCtrl[] fields = dialog switch {
                FindDialog find => [find.FindField, find.ReplaceField],
                GoToLineDialog goTo => [goTo.Field],
                NameDialog names => [names.Field],
                // The names of commands are in Hebrew.
                CommandPaletteDialog => [],
                FilterListDialog list => [list.Filter],
                SettingsDialog settings => [settings.Files.Excludes, settings.Associations.Others],
                _ => [],
            };
            foreach (var field in fields) {
                IsLeftToRight(field).Should().BeTrue($"a field of {name}");
            }
        });
        WindowCatalog.WithSearchPage(window => {
            var page = window.SearchPane;
            foreach (var field in (TextCtrl[])[page.QueryField!, page.IncludeField!, page.ExcludeField!]) {
                IsLeftToRight(field).Should().BeTrue("a field of the search page");
            }
        });
    });

    // The same check on a field left alone, so it can't pass by never failing.
    [Fact]
    public Task AnyOtherFieldIsRightToLeftInHebrew() => Gui.Run(() => {
        using var scope = ScopeOf("he");

        var palettes = 0;
        WindowCatalog.WithDialogs((_, dialog) => {
            if (dialog is UpdateDialog update) {
                IsLeftToRight(update.Notes).Should().BeFalse("the release notes are in Hebrew");
            } else if (dialog is CommandPaletteDialog palette) {
                IsLeftToRight(palette.Filter).Should().BeFalse("the names of commands are in Hebrew");
                palettes++;
            }
        });
        palettes.Should().Be(1);
    });

    [Theory]
    [InlineData("en")]
    [InlineData("he")]
    public Task TheEditorStaysLeftToRight(string language) => Gui.Run(() => {
        using var scope = ScopeOf(language);
        WindowCatalog.WithMainWindow(window => {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            var page = window.Tabs.Current!;
            page.ShowText("abc.\nde", "a.txt");

            Check();
            page.IsWordWrapped = true;
            Check();

            void Check() {
                IsLeftToRight(page.Editor).Should().BeTrue();
                var first = page.Editor.PositionToCoords(0)!.Value;
                var last = page.Editor.PositionToCoords(3)!.Value;
                first.X.Should().BeInRange(0, page.FromDip(10), "a line starts at the left edge");
                last.X.Should().BeGreaterThan(first.X);
            }
        });
    });

    // The same keys in both languages, and the same places: a line in Hebrew and one that ends with punctuation too.
    [Fact]
    public Task TheCaretAndTheSelectionMoveAsInEnglish() => Gui.Run(() => {
        var english = Walk("en");
        var hebrew = Walk("he");

        english.Should().OnlyHaveUniqueItems(static step => step.Key).And.Contain(static step => step.Start != step.End);
        hebrew.Should().Equal(english);
    });

    /// <summary>
    /// Presses each key in the editor of a main window in <paramref name="language"/>, on each line of a text, and
    /// says what was selected after it and where the caret was drawn.
    /// </summary>
    private static List<(string Key, int Start, int End, int CaretX)> Walk(string language) {
        const int Home = 0x24;
        const int End = 0x23;
        const string Text = "if (x) {\n\u05E9\u05DC\u05D5\u05DD abc!\n}";
        List<(string Key, int Start, int End, int CaretX)> steps = [];
        using InterfaceLanguageScope scope = new(language);
        WindowCatalog.WithMainWindow(window => {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            var page = window.Tabs.Current!;
            page.ShowText(Text, ".txt");
            page.Editor.SetFocus();
            (string Name, Action<nint> Press)[] keys = [
                ("Right", static editor => KeyPresser.PressKey(editor, KeyPresser.Right)),
                ("Left", static editor => KeyPresser.PressKey(editor, KeyPresser.Left)),
                ("Home", static editor => KeyPresser.PressKey(editor, Home)),
                ("End", static editor => KeyPresser.PressKey(editor, End)),
                ("Shift+Right", static editor => KeyPresser.PressKeyWithShift(editor, KeyPresser.Right)),
                ("Shift+Left", static editor => KeyPresser.PressKeyWithShift(editor, KeyPresser.Left)),
                ("Shift+Home", static editor => KeyPresser.PressKeyWithShift(editor, Home)),
                ("Shift+End", static editor => KeyPresser.PressKeyWithShift(editor, End)),
                ("Ctrl+Right", static editor => KeyPresser.PressKeyWithControl(editor, KeyPresser.Right)),
                ("Ctrl+Left", static editor => KeyPresser.PressKeyWithControl(editor, KeyPresser.Left)),
            ];
            foreach (var start in (int[])[2, 12, 20]) {
                foreach (var (name, press) in keys) {
                    page.Editor.InsertionPoint = start;
                    press(page.Editor.NativeHandle);
                    NativeMethods.GetCaretPos(out var caret).Should().BeTrue();
                    var selected = page.Editor.SelectionStart;
                    steps.Add(($"{name} from {start}", selected, selected + page.Editor.SelectionLength, (int)(caret & 0xFFFFFFFF)));
                }
            }
        });
        return steps;
    }

    private static InterfaceLanguageScope ScopeOf(string language) => new(language);

    /// <summary>
    /// Whether the control's text reads and is aligned left to right, from Windows' own styles: wxWidgets says
    /// left to right of any RichEdit.
    /// </summary>
    private static bool IsLeftToRight(TextCtrl field) {
        // WinUser.h: WS_EX_LAYOUTRTL, WS_EX_RIGHT; ES_CENTER and ES_RIGHT.
        const long Mirrored = 0x00400000 | 0x1000 | NativeWindowStyle.WsExRtlReading;
        const long Aligned = 0x0003;
        return (NativeMethods.GetWindowLongPtr(field.NativeHandle, NativeWindowStyle.GwlExStyle) & Mirrored) == 0
            && (NativeMethods.GetWindowLongPtr(field.NativeHandle, NativeMethods.GwlStyle) & Aligned) == 0;
    }
}
