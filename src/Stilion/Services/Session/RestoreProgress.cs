using Oire.Stilion.Ui;

namespace Oire.Stilion.Services.Session;

/// <summary>
/// How far a window's restore has come: the window as the session kept it, and for each of its tabs,
/// in the session's order, whether it's back yet and on which page. While a window is restored, the
/// session written, as when the user exits meanwhile, keeps the tabs not back yet as the session kept
/// them, with their backups (<see cref="MainWindow.CaptureState"/>).
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class RestoreProgress {
    private readonly EditorPage?[] pages;
    private readonly bool[] done;

    /// <summary>The progress of restoring <paramref name="state"/>, with no tab back yet.</summary>
    public RestoreProgress(WindowState state) {
        ArgumentNullException.ThrowIfNull(state);

        State = state;
        pages = new EditorPage?[state.Tabs.Count];
        done = new bool[state.Tabs.Count];
    }

    /// <summary>The window as the session kept it.</summary>
    public WindowState State { get; }

    /// <summary>The tabs not back yet, as the session kept them.</summary>
    public IEnumerable<TabState> NotBackYet => State.Tabs.Where((_, index) => !done[index]);

    /// <summary>
    /// Whether any tab has come back, or couldn't, or the window is shown without any (<see cref="Begin"/>): what it shows is
    /// kept with the tabs still to come.
    /// </summary>
    public bool HasStarted { get; private set; }

    /// <summary>The window is shown, no tab being back yet: what the user does in it is kept from now on.</summary>
    public void Begin() => HasStarted = true;

    /// <summary>
    /// The tab at <paramref name="index"/> is done: back on <paramref name="page"/>, or not coming
    /// back when it's null (its file gone, or a file another tab holds). Unsaved text that didn't come back with it
    /// is the session's to keep (<see cref="SessionService.KeepForLater"/>).
    /// </summary>
    public void Restored(int index, EditorPage? page) {
        done[index] = true;
        pages[index] = page;
        HasStarted = true;
    }

    /// <summary>Whether the tab at <paramref name="index"/> is done, back or not coming back.</summary>
    public bool IsDone(int index) => done[index];

    /// <summary>The page the tab at <paramref name="index"/> came back on; null when it isn't back.</summary>
    public EditorPage? PageAt(int index) => pages[index];
}
