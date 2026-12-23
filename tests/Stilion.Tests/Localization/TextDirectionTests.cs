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
        using (new InterfaceLanguageScope("he", SampleCatalogs.Good)) {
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
                SettingsDialog settings => [settings.Files.Excludes],
                _ => [],
            };
            foreach (var field in fields) {
                IsLeftToRight(field).Should().BeTrue($"a field of {name}");
            }
        });
    });

    // The same check on a field left alone, so it can't pass by never failing.
    [Fact]
    public Task AnyOtherFieldIsRightToLeftInHebrew() => Gui.Run(() => {
        using var scope = ScopeOf("he");

        WindowCatalog.WithDialogs((_, dialog) => {
            if (dialog is LanguageDialog language) {
                IsLeftToRight(language.Filter).Should().BeFalse();
            }
        });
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

    private static InterfaceLanguageScope ScopeOf(string language) =>
        language == "he" ? new InterfaceLanguageScope("he", SampleCatalogs.Good) : new InterfaceLanguageScope(language);

    /// <summary>
    /// Whether the control's text reads and is aligned left to right, from Windows' own styles: wxWidgets says
    /// left to right of any RichEdit.
    /// </summary>
    private static bool IsLeftToRight(TextCtrl field) {
        // WinUser.h: WS_EX_LAYOUTRTL, WS_EX_RIGHT; ES_CENTER and ES_RIGHT.
        const long Mirrored = 0x00400000 | 0x1000 | EditStyle.WsExRtlReading;
        const long Aligned = 0x0003;
        return (NativeMethods.GetWindowLongPtr(field.NativeHandle, EditStyle.GwlExStyle) & Mirrored) == 0
            && (NativeMethods.GetWindowLongPtr(field.NativeHandle, NativeMethods.GwlStyle) & Aligned) == 0;
    }
}
