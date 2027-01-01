using Oire.Stilion.Services.Configuration;
using WxKit;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// A page of the Settings dialog: its fields in one column, each label just above its field and
/// created just before it, so a screen reader names the field after it. It shows the settings it was
/// given, and writes its fields back (<see cref="WriteTo"/>) only once every page checks out
/// (<see cref="Check"/>). Sizes come from <see cref="Window.FromDip(Int32)"/>, so they scale with the DPI.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal abstract class SettingsPanel: Panel {
    /// <summary>The space between the rows and around the page, in device-independent pixels.</summary>
    private const int GapWidth = 8;

    /// <summary>How wide a note is before it wraps, in device-independent pixels.</summary>
    private const int NoteWidth = 360;

    private readonly BoxSizer column = new(Orientation.Vertical);

    /// <summary>Creates the page in <paramref name="parent"/>, the dialog's list of pages.</summary>
    protected SettingsPanel(Window parent) : base(parent) { }

    /// <summary>The page's name in the list of pages.</summary>
    public abstract string Title { get; }

    /// <summary>What's wrong with the page's fields, or null when they can be saved.</summary>
    public virtual FieldError? Check() => null;

    /// <summary>
    /// <paramref name="settings"/> with the page's fields in its section, the rest of the section,
    /// what this version doesn't know included, as it was.
    /// </summary>
    public abstract AppSettings WriteTo(AppSettings settings);

    /// <summary>
    /// What the page changes beside the settings, once they're saved; says in short sentences what was left out, or null
    /// when nothing was.
    /// </summary>
    public virtual string? ApplyChanges() => null;

    /// <summary>The page was chosen, each time: what takes long to read waits until then.</summary>
    public virtual void OnChosen() { }

    /// <summary>The user comes back to the dialog from another window, and the focus isn't there yet.</summary>
    public virtual void OnReturned() { }

    /// <summary>The space between the rows, scaled for the DPI.</summary>
    protected int Gap => FromDip(GapWidth);

    /// <summary>Adds a label to the column; create its field just after it.</summary>
    protected StaticText AddLabel(string text) {
        StaticText label = new(this, text);
        column.Add(label, new SizerFlags().Border(Direction.Top, Gap));
        return label;
    }

    /// <summary>Adds <paramref name="field"/> to the column, under its label, as wide as the page.</summary>
    protected void AddField(Window field, int proportion = 0) =>
        column.Add(field, new SizerFlags(proportion).Expand().Border(Direction.Top, Gap / 2));

    /// <summary>Adds <paramref name="sizer"/>, a row of fields, to the column, under its label.</summary>
    protected void AddRow(Sizer sizer) => column.Add(sizer, new SizerFlags().Expand().Border(Direction.Top, Gap / 2));

    /// <summary>
    /// Adds a control that carries its own label, a check box or a radio button, with the gap above it.
    /// </summary>
    protected void AddLabeled(Window control) => column.Add(control, new SizerFlags().Border(Direction.Top, Gap));

    /// <summary>Adds a note about the field above it, wrapped to a readable width; it names no field.</summary>
    protected StaticText AddNote(string text) {
        StaticText note = new(this, text);
        note.Wrap(FromDip(NoteWidth));
        column.Add(note, new SizerFlags().Border(Direction.Top, Gap / 2));
        return note;
    }

    /// <summary>Adds a note whose text changes (<see cref="SetNote"/>), with room for <paramref name="lines"/> lines.</summary>
    protected StaticText AddNote(string text, int lines) {
        var note = AddNote(text);
        note.MinSize = new Size(-1, lines * GetTextExtent("X").Height);
        return note;
    }

    /// <summary>Gives a note another text, wrapped as <see cref="AddNote(String)"/> does.</summary>
    protected void SetNote(StaticText note, string text) {
        ArgumentNullException.ThrowIfNull(note);

        note.Label = text;
        note.Wrap(FromDip(NoteWidth));
        // A text with more lines than there's room for takes it from the page's other fields.
        note.MinSize = new Size(-1, Math.Max(note.MinSize.Height, note.BestSize.Height));
        Layout();
    }

    /// <summary>Puts the column on the page with the page's border around it; call it last.</summary>
    protected void Finish() {
        BoxSizer border = new(Orientation.Vertical);
        border.Add(column, new SizerFlags(1).Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, Gap));
        Sizer = border;
    }
}
