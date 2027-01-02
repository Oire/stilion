using Oire.Stilion.Coloring;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.SettingsPages;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// File, Settings: the pages General, Editor, Appearance, Files and File Associations in a list on the left, the page
/// chosen on the right, and OK, Cancel and Apply. The pages show the settings in force when it
/// opened, and nothing changes until OK or Apply, which check every page first: a field that can't
/// be saved says why, its page is chosen and the field gets the focus, and the dialog stays open.
/// Cancel, or Escape, closes it and changes nothing more. OK and Apply save through
/// <see cref="SettingsService.Update"/>, whose <see cref="SettingsService.Changed"/> every open window
/// follows at once; a new interface language applies at the next start, as the General page says. What a page changes
/// beside the settings comes last (<see cref="SettingsPanel.ApplyChanges"/>), and Cancel doesn't undo it once it was applied.
/// </summary>
/// <remarks>
/// <para>
/// The pages are in a <see cref="Listbook"/>, whose list of pages, named "Pages", has the focus first.
/// Tab goes from it into the page chosen, then to the buttons. Ctrl+Tab and Ctrl+Page Down choose the
/// next page, Ctrl+Shift+Tab and Ctrl+Page Up the one before, from anywhere in the dialog, as in
/// Windows' property sheets, and the focus goes to the list, which the screen reader reads the page's
/// name from: wxWidgets' list book doesn't do it itself, as its notebook does.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class SettingsDialog: Dialog {
    private readonly SettingsService settings;
    private readonly IAnnouncer announcer;
    private readonly SettingsPanel[] pages;

    /// <summary>Whether another window was active since this one last was.</summary>
    private bool wasLeft;

    /// <summary>Creates the dialog over <paramref name="parent"/>, showing the settings in force.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="settings">The settings shown, and saved by OK and Apply.</param>
    /// <param name="themes">The themes the Appearance page lists and imports into.</param>
    /// <param name="associations">Which files open in Stilion, which the File Associations page shows and changes.</param>
    /// <param name="announcer">Says what Apply and Import Theme did, and what the File Associations page has to say.</param>
    public SettingsDialog(
        Window parent,
        SettingsService settings,
        ThemeCatalog themes,
        AssociationService associations,
        IAnnouncer announcer
    )
        : base(parent, DialogTitle, style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(themes);
        ArgumentNullException.ThrowIfNull(associations);
        ArgumentNullException.ThrowIfNull(announcer);

        this.settings = settings;
        this.announcer = announcer;
        var current = settings.Current;

        // The label first, though the list is the book's own child: the book is named after it
        // through the label, and its list through AccessibleName.
        // TRANSLATORS: The list of the settings' pages: General, Editor, Appearance, Files, File Associations.
        PagesLabel = new StaticText(this, _("&Pages:"));
        Pages = new Listbook(this);
        PageList = Pages.ListView ?? throw new InvalidOperationException("The list book has no list.");
        PageList.AccessibleName = PagesName;
        General = new GeneralSettingsPage(Pages, current.General, current.Notifications, current.Updates);
        Editor = new EditorSettingsPage(Pages, current.Editor);
        Appearance = new AppearanceSettingsPage(Pages, current.Appearance, themes, announcer);
        Files = new FilesSettingsPage(Pages, current.Files);
        Associations = new AssociationsSettingsPage(Pages, associations, announcer);
        pages = [General, Editor, Appearance, Files, Associations];
        foreach (var page in pages) {
            Pages.AddPage(page, page.Title);
        }

        // The list book leaves the column at its width for any list, too narrow for most languages' titles.
        PageList.SetColumnWidth(0, ListColumnWidth.AutoSize);
        Pages.SelectedIndex = 0;
        Pages.PageChanged += (_, e) => {
            e.Skip();
            TellChosen();
        };
        Activated += (_, e) => {
            // wxWidgets gives the focus back after this.
            e.Skip();
            if (e.IsActive && wasLeft) {
                foreach (var page in pages) {
                    page.OnReturned();
                }
            }

            wasLeft = !e.IsActive;
        };

        var buttons = CreateStdDialogButtonSizer(DialogButtons.Ok | DialogButtons.Cancel | DialogButtons.Apply);
        OkButton = buttons.AffirmativeButton ?? throw new InvalidOperationException("The dialog has no OK button.");
        ApplyButton = buttons.ApplyButton ?? throw new InvalidOperationException("The dialog has no Apply button.");
        // Before wxWidgets' own handler, which would close the dialog whatever the fields hold.
        OkButton.Click += (_, e) => {
            if (Apply()) {
                // wxWidgets closes the dialog, modal or not.
                e.Skip();
            }
        };
        ApplyButton.Click += (_, _) => {
            // Nothing on the screen changes, so a screen reader user would hear nothing of it.
            if (Save(out var note) == true) {
                // In one announcement: of two, a screen reader may cut off the first.
                var applied = _("Settings applied.");
                announcer.Announce(note is null ? applied : Sentences.Join(applied, note), AnnouncementPriority.Medium);
            }
        };
        // Accelerators of the dialog's own, so they reach it before the focused control.
        Accelerators = [
            new Accelerator(KeyModifiers.Control, KeyCode.Tab, (int)CommandId.NextTab),
            new Accelerator(KeyModifiers.Control, KeyCode.PageDown, (int)CommandId.NextTab),
            new Accelerator(KeyModifiers.Control | KeyModifiers.Shift, KeyCode.Tab, (int)CommandId.PreviousTab),
            new Accelerator(KeyModifiers.Control, KeyCode.PageUp, (int)CommandId.PreviousTab),
        ];
        Bind(EventType.MenuItemClick, (int)CommandId.NextTab, (_, _) => ChoosePage(isForward: true));
        Bind(EventType.MenuItemClick, (int)CommandId.PreviousTab, (_, _) => ChoosePage(isForward: false));
        ShowProblem = message =>
            MessageBox.Show(message, DialogTitle, MessageDialogStyle.Ok | MessageDialogStyle.IconWarning, this);
        ShowError = message =>
            MessageBox.Show(message, DialogTitle, MessageDialogStyle.Ok | MessageDialogStyle.IconError, this);

        var border = FromDip(10);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(PagesLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Pages, new SizerFlags(1).Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(buttons, new SizerFlags().Expand().Border(Direction.All, border));
        Sizer = sizer;
        Fit();
        MinSize = Size;
        CenterOnParent();
        PageList.SetFocus();
    }

    /// <summary>The dialog's title.</summary>
    internal static string DialogTitle => _("Settings");

    /// <summary>The accessible name of the list of pages, the label's words.</summary>
    internal static string PagesName => _("Pages");

    /// <summary>The label before the pages.</summary>
    internal StaticText PagesLabel { get; }

    /// <summary>The pages, listed on the left.</summary>
    internal Listbook Pages { get; }

    /// <summary>The list of pages, named "Pages", which has the focus first.</summary>
    internal ListView PageList { get; }

    /// <summary>The General page: the interface language, Ctrl+Tab's order, Windows notifications and updates.</summary>
    internal GeneralSettingsPage General { get; }

    /// <summary>The Editor page: the font, word wrap for new tabs, and the large-file limit.</summary>
    internal EditorSettingsPage Editor { get; }

    /// <summary>The Appearance page: the themes, and Import Theme.</summary>
    internal AppearanceSettingsPage Appearance { get; }

    /// <summary>The Files page: what the explorer and searches hide, and whether deleting asks.</summary>
    internal FilesSettingsPage Files { get; }

    /// <summary>The File Associations page: which files open in Stilion.</summary>
    internal AssociationsSettingsPage Associations { get; }

    /// <summary>The OK button, the dialog's default.</summary>
    internal Button OkButton { get; }

    /// <summary>The Apply button.</summary>
    internal Button ApplyButton { get; }

    /// <summary>
    /// Says why a field can't be saved, before the field gets the focus, or what a page left out; tests replace it, since the
    /// message box waits for the user.
    /// </summary>
    internal Action<string> ShowProblem { get; set; }

    /// <summary>Says the settings couldn't be saved; tests replace it, since the message box waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>
    /// What a page still has to say of what OK did; null for nothing. Whoever shows the dialog says it once the dialog is gone
    /// and the focus is back, or a screen reader would cut it off. The dialog can't wait for that by itself: wxWidgets runs
    /// what was posted before a modal dialog returns.
    /// </summary>
    internal string? ClosingNote { get; private set; }

    /// <summary>
    /// What OK does, and Apply but for what it says: checks every page; when one can't be saved, chooses it, says why
    /// (<see cref="ShowProblem"/>), gives its field the focus and says false. Otherwise puts the pages'
    /// fields in force and saves them (<see cref="SettingsService.Update"/>), saying when they couldn't
    /// be saved or when a new language waits for the next start, then has the pages change what isn't in the settings
    /// (<see cref="SettingsPanel.ApplyChanges"/>), saying what they left out, and says true. What else a page has to say
    /// is left in <see cref="ClosingNote"/>.
    /// </summary>
    internal bool Apply() {
        if (Save(out var note) is null) {
            return false;
        }

        ClosingNote = note;
        return true;
    }

    /// <summary>Chooses <paramref name="page"/>, as the user does in the list of pages; the focus stays where it is.</summary>
    internal void ShowPage(SettingsPanel page) {
        Pages.SelectedIndex = Pages.FindPage(page);
        // wxWidgets raises no event for a page chosen from code.
        TellChosen();
    }

    /// <summary>
    /// Has the dialog open on <paramref name="page"/>, rather than on the first one. Call it just before showing the dialog:
    /// the list of pages has the focus with that page chosen, and the page hears of it once the dialog is shown, since what
    /// it then says would be lost in what the screen reader says of a new dialog.
    /// </summary>
    internal void OpenOn(SettingsPanel page) {
        Pages.SelectedIndex = Pages.FindPage(page);
        Application.Post(() => {
            if (!IsDisposed) {
                TellChosen();
            }
        });
    }

    /// <summary>
    /// What <see cref="Apply"/> does; says whether no page left anything out, or null when a page can't be saved.
    /// </summary>
    /// <param name="note">
    /// What the user should still be told of what was done; null when there's nothing, or it was shown with what was left out.
    /// </param>
    private bool? Save(out string? note) {
        note = null;
        foreach (var page in pages) {
            if (page.Check() is not { } error) {
                continue;
            }

            ShowPage(page);
            ShowProblem(error.Message);
            error.Field.SetFocus();
            if (error.Field is TextCtrl field) {
                field.SelectAll();
            }

            return null;
        }

        var before = settings.Current;
        // Onto the settings in force now, so what changed meanwhile, such as the recent files, stays.
        var after = pages.Aggregate(before, (edited, page) => page.WriteTo(edited));
        if (!settings.Update(after)) {
            // TRANSLATORS: "It" is Stilion.
            ShowError(_("Stilion couldn't save the settings, so they last only until it closes."));
        }

        var language = settings.Current.General.InterfaceLanguage;
        if (!String.Equals(before.General.InterfaceLanguage, language, StringComparison.Ordinal)) {
            announcer.Announce(GeneralSettingsPage.RestartNote, AnnouncementPriority.Medium);
        }

        var isWhole = true;
        foreach (var page in pages) {
            var changes = page.ApplyChanges();
            if (changes.LeftOut is { } left) {
                isWhole = false;
                ShowProblem(changes.Note is null ? left : Sentences.Join(left, changes.Note));
            } else if (changes.Note is { } more) {
                note = note is null ? more : Sentences.Join(note, more);
            }
        }

        return isWhole;
    }

    /// <summary>
    /// Ctrl+Tab and Ctrl+Page Down: chooses the next page, or with <paramref name="isForward"/> false,
    /// as Ctrl+Shift+Tab and Ctrl+Page Up, the one before, going round, and gives the list of pages the
    /// focus, which the screen reader reads the page's name from.
    /// </summary>
    internal void ChoosePage(bool isForward) {
        Pages.AdvanceSelection(isForward);
        PageList.SetFocus();
    }

    private void TellChosen() => pages[Pages.SelectedIndex].OnChosen();
}
