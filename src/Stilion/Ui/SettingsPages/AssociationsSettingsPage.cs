using System.ComponentModel;
using System.Diagnostics;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// The File Associations page of Settings: a tree of the kinds of files Stilion can open, each type with a check box, a field
/// for types no kind has, and a button for Windows' own settings. It changes Windows' associations
/// (<see cref="AssociationService"/>), which the settings file says nothing of, and only those the user changed here.
/// </summary>
/// <remarks>
/// <para>
/// What Windows has is read as the page is first chosen (<see cref="OnChosen"/>), since that takes a moment, again once
/// changes are applied, and as the user comes back to the dialog (<see cref="OnReturned"/>), who may have been in Windows'
/// settings.
/// </para>
/// <para>
/// A sentence under the tree says that Windows asks when other programs open a type too, and it's announced the first time
/// that comes up, in the tree or as a type typed in the field is applied, never again. When the user tries to change a type
/// that Windows is set to open in a program, another takes its place, which says why it stays, and is announced each time.
/// </para>
/// </remarks>
internal sealed class AssociationsSettingsPage: SettingsPanel {
    /// <summary>How high the tree is at least, in device-independent pixels.</summary>
    private const int TreeHeight = 150;

    /// <summary>How many lines the sentence under the tree has room for.</summary>
    private const int NoteLines = 4;

    private readonly AssociationService service;
    private readonly IAnnouncer announcer;
    private readonly ILogger logger = Log.ForContext<AssociationsSettingsPage>();
    private readonly AssociationTree tree;

    /// <summary>The types the field had when they were last read: those no kind has that Stilion opens.</summary>
    private IReadOnlyList<string> others = [];

    /// <summary>The field's text when it was last read; any other is the user's.</summary>
    private string othersText = String.Empty;

    /// <summary>The types that couldn't be changed here when the user last tried to: the button for Windows' settings is for them.</summary>
    private IReadOnlyList<string> lastLeft = [];

    private bool isRead;
    private bool hasToldOfAsking;

    /// <summary>Creates the page in <paramref name="parent"/>, the dialog's list of pages, with an empty tree.</summary>
    /// <param name="parent">The dialog's list of pages.</param>
    /// <param name="service">What says and changes which files open in Stilion.</param>
    /// <param name="announcer">Says why a type can't be changed here, and that Windows will ask.</param>
    public AssociationsSettingsPage(Window parent, AssociationService service, IAnnouncer announcer) : base(parent) {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(announcer);

        this.service = service;
        this.announcer = announcer;
        if (!service.CanChange) {
            Reason = AddNote(NotInstalled);
        }

        TreeLabel = AddLabel(_("&Files Stilion opens:"));
        tree = new AssociationTree(this);
        tree.Control.MinSize = new Size(-1, FromDip(TreeHeight));
        tree.Control.IsEnabled = service.CanChange;
        tree.Toggled += OnToggled;
        AddField(tree.Control, 1);
        Note = AddNote(String.Empty, NoteLines);

        // TRANSLATORS: The label of a field for the types of file that the list above it doesn't have, such as ".foo .bar": it
        // says how to type several.
        OthersLabel = AddLabel(_("&Other file types, with spaces between them:"));
        Others = TextDirection.MakeLeftToRight(this, () => new TextCtrl(this));
        Others.IsEnabled = service.CanChange;
        ClipboardHandler.AttachToField(Others);
        AddField(Others);
        // TRANSLATORS: A button that opens the Default apps page of Windows' settings. "Default apps" as Windows calls it.
        WindowsButton = new Button(this, _("&Windows' Default Apps..."));
        WindowsButton.Click += (_, _) => OpenWindowsSettings();
        AddLabeled(WindowsButton);
        OpenAddress = Open;
        ShowError = message => MessageBox.Show(
            message,
            _("Settings"),
            MessageDialogStyle.Ok | MessageDialogStyle.IconError,
            this
        );
        if (service.CanChange) {
            ShowNote(AskingNote);
        }

        Finish();
    }

    /// <inheritdoc/>
    public override string Title =>
        // TRANSLATORS: A page of Settings, where the user chooses which files open in Stilion by themselves.
        _("File Associations");

    /// <summary>Why nothing can be changed in a copy that isn't installed.</summary>
    internal static string NotInstalled =>
        _("This copy of Stilion isn't installed, so it can't change which files Stilion opens.");

    /// <summary>That Windows asks about a type other programs open too.</summary>
    internal static string AskingNote =>
        // TRANSLATORS: "A type" is a type of file, such as .cs.
        _("When other programs can open a type too, Windows asks which one to use the next time you open such a file.");

    /// <summary>The line above the tree that says why nothing can be changed; null when it can.</summary>
    internal StaticText? Reason { get; }

    /// <summary>The label of the tree.</summary>
    internal StaticText TreeLabel { get; }

    /// <summary>The kinds of files and their types.</summary>
    internal AssociationTree Tree => tree;

    /// <summary>The sentence under the tree.</summary>
    internal StaticText Note { get; }

    /// <summary>The label of <see cref="Others"/>.</summary>
    internal StaticText OthersLabel { get; }

    /// <summary>The types no kind has, with spaces between them.</summary>
    internal TextCtrl Others { get; }

    /// <summary>Opens Windows' own settings for this.</summary>
    internal Button WindowsButton { get; }

    /// <summary>Opens an address of Windows' settings, and says whether it could; tests replace it, since it opens a window.</summary>
    internal Func<string, bool> OpenAddress { get; set; }

    /// <summary>Says Windows' settings couldn't be opened; tests replace it, since the message box waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>
    /// Why the types of <paramref name="associations"/> can't be changed here: Windows is set to open them in Stilion, or in
    /// another program, named when there's one type and Windows has a name for it. Who set it isn't said: Windows does it
    /// itself for some types.
    /// </summary>
    internal static string Explain(IReadOnlyList<FileAssociation> associations) {
        ArgumentNullException.ThrowIfNull(associations);

        var ofStilion = associations.Where(static each => each.State == AssociationState.ChosenStilion).ToList();
        var ofOthers = associations.Where(static each => each.State != AssociationState.ChosenStilion).ToList();
        if (ofStilion.Count > 0 && ofOthers.Count > 0) {
            return Sentences.Join(Explain(ofOthers), Explain(ofStilion));
        }

        var types = RightToLeftText.Join(associations.Select(static each => each.Extension));
        if (ofStilion.Count > 0) {
            // TRANSLATORS: {0} is a type of file, such as .cs, or several with commas between them.
            return _("Windows is set to open {0} files in Stilion. Only Windows' settings can change that.", types);
        }

        return ofOthers is [{ Program: { } program }]
            // TRANSLATORS: {0} is a type of file, such as .txt, {1} the name of a program, such as Notepad.
            ? _("Windows is set to open {0} files in {1}. Only Windows' settings can change that.", types, program)
            // TRANSLATORS: {0} is a type of file, such as .cs, or several with commas between them.
            : _("Windows is set to open {0} files in another program. Only Windows' settings can change that.", types);
    }

    /// <summary>Reads what Windows has, the first time; a copy that isn't installed says each time that nothing can be changed.</summary>
    public override void OnChosen() {
        if (!isRead) {
            isRead = true;
            var kinds = FileKindCatalog.GetKinds();
            var types = kinds.SelectMany(static kind => kind.Extensions).ToList();
            var typed = service.ReadOtherExtensions();
            var associations = service.Read([.. types, .. typed]);
            tree.Fill(kinds, [.. associations.Take(types.Count)]);
            ShowOthers([.. associations.Skip(types.Count)]);
        }

        if (!service.CanChange) {
            // Neither the line nor what it's about can have the focus.
            announcer.Announce(NotInstalled, AnnouncementPriority.Medium);
        }
    }

    /// <summary>Reads again what the user didn't change here, since they may have changed it in Windows.</summary>
    public override void OnReturned() {
        if (isRead) {
            Reread(keepsChanges: true);
        }
    }

    /// <inheritdoc/>
    public override FieldError? Check() {
        if (!IsOthersChanged) {
            return null;
        }

        foreach (var typed in FileTypeParser.Split(Others.Value)) {
            if (FileTypeParser.Parse(typed) is not { } extension) {
                return new FieldError(
                    Others,
                    // TRANSLATORS: {0} is what was typed as a type of file, such as tar.gz. "tmp" is an example of a type,
                    // typed so in every language.
                    _("{0} isn't a type of file. Type only what comes after the last dot of a file's name, such as tmp.", typed)
                );
            }

            if (FileTypeParser.IsOfWindows(extension)) {
                return new FieldError(
                    Others,
                    // TRANSLATORS: {0} is a type of file Windows itself runs or opens, such as .exe.
                    _("Windows needs {0} files for itself, so Stilion can't have them. Take {0} out of the field.", extension)
                );
            }
        }

        return null;
    }

    /// <inheritdoc/>
    /// <remarks>None of it is in the settings: see <see cref="ApplyChanges"/>.</remarks>
    public override AppSettings WriteTo(AppSettings settings) => settings;

    /// <summary>
    /// Changes the associations the user changed here, and nothing when there are none. A type typed in the field that a kind
    /// has is checked in the tree instead. Only now is it known whether Windows will ask about a type typed.
    /// </summary>
    public override AppliedChanges ApplyChanges() {
        if (!isRead || !service.CanChange) {
            return AppliedChanges.None;
        }

        var kinds = tree.Types.ToDictionary(static type => type.Association.Extension);
        List<string> added = [];
        List<string> removed = [];
        if (IsOthersChanged) {
            var typed = FileTypeParser.Split(Others.Value).Select(FileTypeParser.Parse).OfType<string>().ToHashSet();
            foreach (var extension in typed.Except(others)) {
                if (!kinds.TryGetValue(extension, out var type)) {
                    added.Add(extension);
                } else if (type.Association.IsChosen && !type.IsChecked) {
                    // It's said below why it stays.
                    added.Add(extension);
                } else {
                    tree.Check(type);
                }
            }

            removed.AddRange(others.Except(typed));
        }

        added.InsertRange(0, tree.Types.Where(static type => type is { IsChanged: true, IsChecked: true }).Select(ExtensionOf));
        removed.InsertRange(0, tree.Types.Where(static type => type is { IsChanged: true, IsChecked: false }).Select(ExtensionOf));
        if (added.Count + removed.Count == 0) {
            // What was typed changes nothing, such as the same types in another order.
            SetOthersText();
            return AppliedChanges.None;
        }

        var changes = service.Apply(added, removed);
        var isAsking = Reread(keepsChanges: false).Any(each =>
            each is { State: AssociationState.OtherProgram, IsRegistered: true } && changes.Done.Contains(each.Extension));
        var note = isAsking && !hasToldOfAsking ? AskingNote : null;
        hasToldOfAsking |= isAsking;
        if (changes.LeftToWindows.Count > 0) {
            lastLeft = changes.LeftToWindows;
        }

        var left = changes.LeftToWindows.Count > 0 ? Explain(service.Read(changes.LeftToWindows)) : null;
        var failed = changes.Failed.Count > 0
            // TRANSLATORS: {0} is a type of file, such as .cs, or several with commas between them.
            ? _("Stilion couldn't change what opens {0} files. The log has the details.", RightToLeftText.Join(changes.Failed))
            : null;
        return new AppliedChanges(left is not null && failed is not null ? Sentences.Join(left, failed) : left ?? failed, note);

        static string ExtensionOf(FileTypeNode type) => type.Association.Extension;
    }

    /// <summary>Whether the field holds something else than what was last read.</summary>
    private bool IsOthersChanged => Others.Value != othersText;

    /// <summary>
    /// Windows' Default Apps: Stilion's page there, or that of every program when Windows has none for it, or when it lacks a
    /// type the user last tried to change here.
    /// </summary>
    internal void OpenWindowsSettings() {
        if (!OpenAddress(service.GetSettingsAddress(lastLeft))) {
            ShowError(_("Windows couldn't open its settings."));
        }
    }

    private bool Open(string address) {
        try {
            // No process comes back for an address that a running program opens.
            using var process = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
            return true;
        } catch (Win32Exception error) {
            logger.Warning(error, "Unable to open {Address}", address);
            return false;
        }
    }

    private void OnToggled(object? sender, AssociationToggle e) {
        var refusal = e.Left.Count > 0 ? Explain(e.Left) : null;
        var shown = refusal is null ? AskingNote : e.IsAsking ? Sentences.Join(refusal, AskingNote) : refusal;
        ShowNote(shown);
        if (refusal is not null) {
            lastLeft = [.. e.Left.Select(static each => each.Extension)];
        }

        var said = e.IsAsking && !hasToldOfAsking ? shown : refusal;
        hasToldOfAsking |= e.IsAsking;
        if (said is not null) {
            announcer.Announce(said, AnnouncementPriority.Medium);
        }
    }

    /// <summary>Reads again, and shows, what Windows has; with <paramref name="keepsChanges"/>, not in place of the user's changes.</summary>
    /// <returns>All that was read: the kinds' types, then the others.</returns>
    private IReadOnlyList<FileAssociation> Reread(bool keepsChanges) {
        var types = tree.Types.Select(static type => type.Association.Extension).ToList();
        var associations = service.Read([.. types, .. service.ReadOtherExtensions()]);
        tree.Show([.. associations.Take(types.Count)], keepsChanges);
        if (!keepsChanges || !IsOthersChanged) {
            ShowOthers([.. associations.Skip(types.Count)]);
        }

        return associations;
    }

    /// <summary>Shows those of <paramref name="associations"/> that Stilion opens in the field, as the tree would check them.</summary>
    private void ShowOthers(IReadOnlyList<FileAssociation> associations) {
        others = [.. associations.Where(static each => each.IsChecked).Select(static each => each.Extension.ToLowerInvariant())];
        othersText = String.Join(' ', others);
        SetOthersText();
    }

    /// <summary>Puts what was last read in the field, unless it's there: the insertion point would go back to the start.</summary>
    private void SetOthersText() {
        if (IsOthersChanged) {
            Others.ChangeValue(othersText);
        }
    }

    private void ShowNote(string text) => SetNote(Note, text);
}
