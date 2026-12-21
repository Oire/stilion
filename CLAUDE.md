# Punctum — Repo Conventions

Punctum is a light, fast, accessible code editor for Windows, designed with screen reader users
(JAWS, NVDA) in mind and meant to be just as good for sighted users: syntax coloring, a VS Code-like
layout and VS Code themes. .NET 10, Windows x64 only in v1. The interface is built with
[WxKit](https://github.com/trypsynth/wxkit) (.NET bindings to wxWidgets). Apache 2.0.

The roadmap is `docs/plans/000-master-plan.md`: read it first. Each phase has its own plan in
`docs/plans/`, and finished ones move to `docs/plans/completed/` (Phase 0 is
`docs/plans/completed/001-coloring-spike.md`). A plan's Context and
"Decisions already made" sections are binding; read them before changing anything they cover. The
house conventions follow Oire's other .NET apps, [PlanCake](https://github.com/Oire/plan-cake) and
[SIC!](https://github.com/Oire/sic).

**Upstream gaps.** A gap in WxKit, wxWidgets or a library goes upstream at once (the user's
decision), and Punctum keeps a small workaround until a pinned release carries the fix. Phase 1's
plan (`002-local-editor-core.md`, in `docs/plans/` or, once done, `docs/plans/completed/`) lists
each in its "Waiting upstream" section: the issue or pull request, the workaround, and what goes
when the fix lands. Read it before moving a package, and remove what the new release makes moot.

## Accessibility is load-bearing

The primary maintainer is blind and uses JAWS. This is not a "nice to have": it drives every
UI decision. The target is WCAG 2.2 AA, read through WCAG2ICT, with JAWS and NVDA.

- **Labels:** every input control gets a visible `StaticText` label created **immediately before**
  it; WxKit takes a control's accessible name from the `StaticText` created just before it. Check
  boxes, radio buttons and buttons carry their own label, with a mnemonic: a `StaticText` before
  one doesn't name it on Windows. Lists
  also get `Window.SetAccessibleName`, with the label's words. Not a RichEdit editor: wxWidgets'
  `SetAccessibleName` replaces its MSAA object, and its role then reads as a client area rather than
  text. `EditorPage` names its editor after its document through MSAA's Dynamic Annotation
  (`AccessibleNamer`), which keeps the role editable text, until a WxKit release's
  `SetAccessibleName` does that itself (wxWidgets/wxWidgets#27563, carried by trypsynth/wxkit#45).
  The explorer's rename field is named the same way (wxWidgets/wxWidgets#27580).
- **No WebView2 in Punctum's process.** On Windows 11, once a process has created a WebView2,
  names set through Dynamic Annotation stop showing for every window in it, and screen readers lose
  the editor's name (found in WxKit's CI, trypsynth/wxkit#45). Show HTML, such as a manual or a
  preview, in the user's browser or in another process.
- **Read-only fields** that show a value (the Settings font field) call `EnableFocusFromKeyboard()`,
  so Tab reaches them: wxWidgets leaves a read-only single-line field out of Tab's order otherwise.
- **Keyboard alternatives:** every mouse interaction has a keyboard equivalent. No exceptions.
- **Commands and menus:** every command is an `AppCommand` in the window's `CommandCatalog`, added
  once it works, and the menus are built from it (`MenuBuilder`). Every menu and item has a
  mnemonic and shows its shortcut. The catalog and the builder refuse a label without a mnemonic,
  an id or a shortcut taken twice, a menu holding a single item, Ctrl+Alt with a letter (AltGr on
  Polish and other layouts) or with an arrow (graphics drivers rotate the screen with it, NVDA and
  JAWS move through tables with it), F1 (kept for Help, User Manual), Alt+1 to Alt+9 (the Window
  menu's open files) and a chord of more than two keystrokes, so a command that breaks one fails
  every test that builds the window. A chord such as Save All's "Ctrl+K S" goes through
  `ChordHandler`, which says on the status bar, and through the announcer, since screen readers
  don't read the status bar by themselves, that the second key is awaited; its menu text ends
  in a no-break space (`AppCommand.ChordEnd`), or wxWidgets would take "Ctrl+K Ctrl+O" for Ctrl+O
  (wxWidgets/wxWidgets#27578). Alt+F4 is File, Close Window, as everywhere in Windows; File, Exit
  has no shortcut. The explorer's commands (`CommandMenu.Explorer`) are on its context menu alone:
  their F2 and Delete are the tree's own keys, never accelerators, which would take them from the
  editor.
- **Every dialog closes with Escape:** Cancel, or No in a confirmation.
- **Never move focus or the selection without saying so.** Work done in the background, such as
  coloring, loading a folder or a file reloaded from disk, must stay silent to screen readers. The
  status bar changes a field only when its text changes, and the line and column only at idle time,
  when the insertion point moved to another: a screen reader may read each change.
- **Messages** announced or shown are short sentences in plain language.
- **Announcements** go through `IAnnouncer`. The app's is a `CompositeAnnouncer`: prism first
  (`PrismAnnouncer`, which speaks only through a screen reader, never a speech engine), and the
  window's `LiveRegion` (`LiveRegionAnnouncer`) only when prism has no screen reader, as with Narrator
  alone, which prism doesn't reach by itself. Never both: NVDA reads the live region's notification
  too. Tests check announcements through `CapturingAnnouncer`, and never let prism pick its best
  backend, JAWS on the maintainer's machine: they ask for `BackendId.NoSpeech` or a
  `RecordingBackend` by id.
- **Test with a screen reader** before declaring a UI task done; `AccessibilityInfo.Of(window)`
  (role, name and state from MSAA, shipped in the WxKit package) covers what tests can check.

## Localization — WxKit gettext

- Every string the user sees goes through `_()` from the start. Import
  `using static WxKit.Gettext;` and mark strings with `_`, plurals `_n`, context `_p`, both `_pn`.
- The gettext domain is `App.Name` (`Punctum`); the project sets
  `<WxKitTranslationDomain>Punctum</WxKitTranslationDomain>`, because WxKit's default is the
  assembly name, `punctum`.
- Code that doesn't reference WxKit (the tokenizer, the Engine) gets its own `_` when it first has
  a user-visible string.
- Translations are gettext catalogs in `po/` (`po/<language>.po`; none yet); WxKit's build compiles
  them with msgfmt and embeds each as `locale/<language>/Punctum.mo` in `punctum.exe`. A catalog
  problem or a missing msgfmt is a build error, so the first catalog adds msgfmt to README's "What you
  need". Settings, General, Interface language lists English and every embedded catalog
  (`InterfaceLanguages`), and a new language applies at the next start.

## Threading

- Every WxKit member must be called on the GUI thread, or it throws.
- `Application.Post(Action)` marshals work onto the GUI thread from any thread; `await` resumes
  there, because `Application.Run` installs a `SynchronizationContext`.

## Layering

- The projects are App (`src/Punctum`), Engine (`src/Punctum.Engine`) and their tests
  (`tests/Punctum.Tests`, `tests/Punctum.Engine.Tests`). The Agent project comes with Phase 5 (see
  the master plan); don't split into more projects for organization's sake.
- The Engine (`Oire.Punctum.Engine`, `net10.0`, `IsAotCompatible`) holds what the Agent will share
  on Linux: text files (encodings, line endings), change tracking (`Engine.Text`), `.editorconfig`,
  ignore rules, the workspace and its file watching. It references no WxKit and nothing
  Windows-only; the app gives it what is Windows' alone (the Recycle Bin) through an interface.
  Its constants live in its own `Utils/Constants`, `ControlText` among them.
- The tokenizer stays in the app, plain .NET with no WxKit reference: coloring happens where the
  text is shown, and the Agent must not carry TextMateSharp and GregsEx. Only the code that
  drives the text control touches WxKit.

## Files, lines and the session

- **The user's folders and files go through `IWorkspace`**, even locally, so Phase 5's
  `RemoteWorkspace` slots in: opening, saving, the explorer's listing, renaming, new files and
  folders, deleting, and watching (`IWorkspace.Watch(folder, includeSubfolders)`). A document keeps
  the workspace it was read through, to save through: the open folder's, or a `LocalWorkspace` on
  its own folder (`MainWindow.WorkspaceOf`). Paths are strings in the workspace's own form, and a
  workspace's path is joined and split by the workspace (`Combine`, `GetParent`, `GetName`), since a
  remote one is a Linux path. `LocalWorkspace` gets the Recycle Bin through `IRecycleBin`
  (`WindowsRecycleBin`). The app's own files, below, are local and use `File` directly.
- **Every line or column the user sees comes from `LineMap`** (`EditorPage.Lines`), the text's
  lines split at `\n` alone, as the tokenizer, the change tracking, the status bar, Go to Line, the
  session and later language servers count them. RichEdit's line messages count display lines (a
  wrapped line is two or more, and so is a VT inside one), so they are never shown and never mixed
  with `LineMap`'s: `Viewport` takes the first and last display lines in view to character
  positions, and those to text lines. WxKit's `PositionFromColumnAndLine` and `GetLineLength` count
  display lines too, and right after an edit `EM_LINEINDEX` returns -1 once for a line RichEdit
  hasn't laid out yet (wxWidgets/wxWidgets#27500): `Viewport` falls back to `EM_CHARFROMPOS` then,
  and tests find line starts from the text.
- **Where the app's files live** (`AppFolders`; the user's decision: what the user chose roams,
  what belongs to the machine stays): `settings.json` (`SettingsService`, System.Text.Json source
  generation), and the imported `themes\` and `grammars\`, in `%APPDATA%\Oire\Punctum`; `logs\` and
  `session\` (`session.json` and `backups\`) in `%LOCALAPPDATA%\Oire\Punctum`. Help, Open Settings
  Folder and Open Log Folder open them. The settings, the session and imported themes are written
  through a temporary file in the same folder and a rename (`SafeFileWriter`); a settings or session file that doesn't parse
  is set aside with `.bad` and logged, and the app starts with the defaults or nothing to restore. A check run (`--smoke`, `--measure-coloring`) and a copy run apart
  (`--instance <name>`) keep everything under `%TEMP%` (`AppFolders.ForCheckRun`), never in the
  user's folders. Tests use a folder of their run's own (`TestFolders`), never the check runs'.
- **Hot exit** (`SessionService`): exiting never asks. File, Exit, closing the last window and
  Windows ending the session (`EndSessionListener`) back up every unsaved tab and write the session,
  which the next start restores, still unsaved; tabs changed since are backed up every 30 seconds in
  the background. Closing a tab asks to save, and so does closing a window while another stays open,
  since its session isn't kept. When a backup or `session.json` can't be written, or the session
  couldn't be read at startup, the last window and File, Exit ask instead, as without a session
  (only Windows ending the session goes on regardless). A backup the restore can't read is never
  deleted in that run, and stays named for its tab while the tab is unchanged. A tab keeps its
  `Lossy` flag through the session. The window shows once its place, folder and current tab are back;
  the other tabs come back behind it, never taking the focus.
- **The command line and the single instance.** `Program.Main` claims WxKit's `SingleInstance`
  before anything else; a copy started later hands over its current folder and paths
  (`CommandLineRouter.CreateMessage`) and exits at once. `CommandLineRouter` opens `<folder>` or
  `<file>[:line[:column]]` (`StartupOptions.ResolvePath`) in the window that has it, or else as the
  master plan says, only once the session is restored, and brings that window to the front: the
  user asked for it. A check run never claims the instance nor keeps a session. A Debug build is
  the same instance as the Punctum in use and uses the user's folders; run it with
  `--instance <name>` while Punctum is open.
- **Auto save** (`AutoSaver`, off by default): after a delay or when the focus leaves the editor. It
  never asks and shows no dialog: it skips an untitled document (hot exit keeps it) and anything that
  would need a question, holds off while the user is asked something or an input method composes,
  and a failure is said once, on the status bar and through the announcer. It reads the file first
  and never writes over one changed or gone since the app read or wrote it (the disk check then
  asks), nor saves a tab restored from its backup before that tab's file is checked.
- **Changes on disk.** The explorer (`ExplorerPane`) loads a folder on its first expansion
  (`IWorkspace.ListAsync`) and follows its watch item by item: never rebuilding the tree nor moving
  the expansion, the selection or the focus, except a selected item gone, whose neighbor is said.
  `DiskChangeWatcher` reloads an open file changed on disk, silently, or asks when its tab has
  unsaved changes, only once the tab is current and its window active.

## Coloring

`docs/spikes/coloring.md` holds the coloring spike's results and verdicts: Native AOT kept,
TextMate rather than tree-sitter, RichEdit with its own UI Automation provider refused (the
user's decision after the JAWS and NVDA manual check), the fallbacks in order, and what Scintilla
needs for JAWS. Read it before changing how the editor is colored.

- **Colors through `SetStyles` only.** Colors go on through WxKit's `TextCtrl.SetStyles`
  (`TextColorizer`), the theme's default color included (`TextColorizer.SetDefaultColor`), and so
  does the editor's font (`TextColorizer.SetFont`, `EditorPage.TextFont`); the background goes
  through `BackgroundColor`, which leaves the modified flag alone. Never
  through `TextCtrl.SetStyle`, which is undoable and marks the control modified, nor wxWidgets'
  `SetFont` or `SetDefaultStyle`, which go through the selection and `EM_SETCHARFORMAT`: moving the
  selection makes screen readers announce it. On Windows, WxKit's native shim colors through
  RichEdit's Text Object Model, one range moved from run to run (trypsynth/wxkit#38).
- **Coloring leaves editing alone.** `SetStyles` freezes the document, suspends undo
  (`tomSuspend`, then `tomResume`), keeps the modified flag, turns `ENM_CHANGE` off and draws the
  control once, when every color is set. The text, the selection (a backward one with its caret at
  its start too), the insertion point and the scroll position stay as they were, and an undo right
  after coloring undoes only the user's last edit. A run outside the text colors nothing. Unfrozen,
  RichEdit puts the first line in view at the top, dropping a scroll position part way into a line,
  so `TextColorizer` scrolls back. `ColoringLeavesEditingAloneTests` prove each of these in the editor as Punctum builds it; keep it
  that way.
- **`TextChanged` during coloring.** RichEdit sends `EN_CHANGE` for every color it sets, even with
  undo suspended; with `ENM_CHANGE` off while `SetStyles` colors, the control raises no
  `TextChanged` for colors.
- **The final paragraph mark.** `SetStyles` styles the text up to `LastPosition`, not RichEdit's
  final paragraph mark after it, and text written after a final line break, or into an empty
  editor, takes that mark's format: the control's own color and font. The controller colors all
  written text anyway; with no controller, `EditorPage` colors text an edit adds at the end, and
  it puts the font on such text either way. The tab stop is measured in the editor's font, so it's
  set again when the font changes.
- **COM objects released at once.** WxKit releases the TOM objects its shim takes; coloring holds
  none of its own. A COM object Punctum does take (TOM's `ITextDocument` and `ITextRange`, for the
  default tab stop, `TabStopSetter`, and for replacing a range without moving the selection,
  `TomDocument.Replace`, until WxKit offers both: "Waiting upstream") gets a wrapper of its own (`UniqueComInterfaceMarshaller`, or `CreateObjectFlags.UniqueInstance`)
  and is released with `ComObject.FinalRelease` as soon as it's used, not left to the finalizer.
- **COM vtables.** `[GeneratedComInterface]` builds the vtable in declaration order, so a missing
  or misplaced method calls the wrong slot and crashes or, worse, silently does something else.
  Every COM interface Punctum declares (`ITextDocument` in `Coloring/Tom`, and any other, such as
  `IAccPropServices` for the editor's name) declares every method of its header in its exact
  place, `IDispatch`'s four first when it derives from it: the ones Punctum calls typed, the rest
  placeholders named `Unused<header name>`, each with its slot number (counting `IUnknown`'s three)
  in its doc comment. `tom.h`'s `long` is `int`. Check a new method's slot against the header
  before calling it.
- **Never set a color the text already shows.** Each color set is work for RichEdit;
  `ShownColorTracker` keeps what each of the tokenizer's lines shows (the line starts are the
  tokenizer's alone), and the controller colors only the stretches that differ. RichEdit gives a
  typed character the format of the one before it, which may not be where comparing the texts put
  the edit (typing `=` after `x ` in `x = 1`), so `EditorPage`, which owns the one
  `TextChangeTracker` and raises `Edited`, gives each change with its slide
  (`TextChange.IncludingSlide`), and the controller colors every character it could have slid over.
  Text pasted or typed over a selection takes one format, all of it, so the page remembers the
  selection (at idle time, before each key, after each edit) and an edit that touches it counts all
  of it as replaced, recolored even where the texts agree. An undo or a redo brings text back in its old formats, wider than the
  change and even with the text unchanged, so an edit with anything to redo before or after it
  (`EM_CANREDO`) forgets what every line shows (`ShownColorTracker.Forget`) and recolors the view.
  With no controller (coloring off, or no grammar), the page sets the default color again,
  through `SetStyles`, after such an edit.
- **An edit tokenizes at once only through the view.** `LineTokenizer.Apply` stops at the last line
  in view (or where the state settles); the lines after it whose state changed, the margin
  included, keep the colors they show until the idle time tokenizes them again in 8 ms steps. A
  scroll, a jump or a resize tokenizes what it brings into view at once. Each line keeps the state
  it was tokenized from, so tokenizing again stops where the state settles after any number of
  edits; the tokenizer hands the controller every line it tokenized (`TakeTokenizedLines`), which
  marks them out of date in `ShownColorTracker`.
- **Every paste is plain text.** RichEdit pastes the richest format on the clipboard, rich text with
  its colors, background, font and bold, which coloring doesn't set back. Every paste (Ctrl+V,
  Shift+Insert, the context menu) reaches wxWidgets' `wxEVT_TEXT_PASTE` first; `EditorPage`
  handles it by writing the clipboard's text with `WriteText`, so pasted text takes the format
  around it, with its line breaks and VT as `\n`.
  Text dragged in and dropped comes in plain too: `RichEditOleCallback`, our own
  `IRichEditOleCallback` set with `EM_SETOLECALLBACK` in place of wxWidgets', takes only Unicode or
  ANSI text in `QueryAcceptData` and refuses rich text alone, files and pictures. It picks the
  format but can't change the text, so a dropped VT stays a VT.
- **No soft line breaks.** RichEdit ends a line at a VT (U+000B) too, which the text's lines, the
  tokenizer's and the tracker's, don't: `EditorPage` types `\n` for Shift+Enter, as for Enter, and
  pasted VT and `\r` become `\n`. A file's text has only `\r\n` and `\r` turned into `\n`
  (`EditorPage.ToControlLineBreaks`); a form feed, NEL and VT stay characters. RichEdit itself turns
  LINE SEPARATOR into VT, PARAGRAPH SEPARATOR into a line break and U+FFFD into a space, so a file
  the editor doesn't hold as read is `Lossy` (`DocumentService.KeepsShownText`): Save asks first.
- **RichEdit's own UI Automation provider is refused.** `UiaProviderBlocker` subclasses the
  editor's window and answers `WM_GETOBJECT` for `UiaRootObjectId` with 0, so UI Automation
  clients read the editor through UI Automation's own RichEdit proxy. `EditorPage` attaches it
  right after creating the editor, before anything can ask for the provider: one already handed out
  stays in use by the client that has it. Why: with RichEdit's own provider, every color set raises
  one or two UI Automation text changes and as many value changes, passed on as WinEvents too, and
  once any UI Automation client, such as JAWS, has touched the control, every color costs 0.6 to
  5 ms instead of about 5 µs, 100 to 1,000 times slower. Nothing in TOM or the event mask stops
  either. With the provider refused, coloring is silent on both channels and fast, and MSAA,
  which JAWS and NVDA read RichEdit through with TOM, is unchanged. The cost is UI Automation
  clients' (Narrator's, and others' such as Voice Access): the proxy raises no text change or
  value change for typing, and its Value pattern stops at 4,095 characters. The manual check
  found JAWS and NVDA echo typing and Backspace, but no screen reader says what an undo put back
  (Phase 1 announces it), and Narrator doesn't read Backspace. Every RichEdit editor gets the
  blocker; taking it off needs the silence tests and the measurements run again, with JAWS
  running.
- **The editor's window is subclassed** (`SetWindowSubclass`) by `UiaProviderBlocker`,
  `AccessibleNamer` and `SidewaysScroller` (which scrolls sideways by a third of the width, as the
  plain Edit control does, rather than a character at a time), until WxKit offers a hook
  (trypsynth/wxkit#52). A subclass procedure is a static `UnmanagedCallersOnly` method, for Native
  AOT, and removes itself on `WM_NCDESTROY`.

## Code style

`.editorconfig` is authoritative and `dotnet format Punctum.slnx --verify-no-changes` runs in CI;
run `dotnet format Punctum.slnx` before pushing.

- File-scoped namespaces; namespaces follow folder names under `Oire.Punctum`.
- Opening brace on the same line; `catch` / `else` / `finally` on the same line as the closing
  brace.
- `public class Foo: Bar`: no space before the colon, one after.
- Four-space indent, LF line endings everywhere, 120-column soft limit.
- `TreatWarningsAsErrors` and `MSBuildTreatWarningsAsErrors`, analyzers at `latest`. Suppress
  anything with a targeted `NoWarn` or attribute and a comment explaining why, never by lowering
  the bar globally.
- **One type per file, strictly:** every class, record, interface and enum has its own file
  named after it, nested types included.
- **Naming:** classes that do work end in `-er`/`-or` (`TextChangeTracker`, `TextColorizer`) or in
  `Service`; records and enums are plain nouns, and so are classes that hold or read something
  rather than work on it (`GrammarCatalog`, `ThemeColors`, `Viewport`) and the `Smoke` check.
  Windows and dialogs are named after what they are (`MainWindow`). No type is named like its
  namespace, which C# can't resolve.
- **Constants** live in `Utils/Constants`: `App`, `ExitCode`, and the Win32 messages and values
  (PascalCase, each doc comment giving the Win32 name and the header it comes from), each in the
  class its kind belongs to (`WindowMessage`, `RichEdit`, `ObjectId`, `WinEvent`,
  `TextObjectModel`). A Win32 value one test helper alone uses (`MsaaReader`'s roles,
  `WinEventRecorder`'s hook range) stays in that helper. A constants class is never named like a
  namespace either (`TextObjectModel`, not `Tom`, beside `Coloring.Tom`).
- `Utils/Constants/App.cs` is named `App`, not `Application`, on purpose: it would shadow
  `WxKit.Application` in every file that imports the namespace. Import it as
  `using App = Oire.Punctum.Utils.Constants.App;`.

## Layout without a designer

- Sizers only, never pixel positions or fixed control sizes. Sizes and spacing come from `FromDip`
  or `ConvertDialogToPixels`, so they scale with the DPI.
- Labels sit before their fields; dialog buttons go in a `StdDialogButtonSizer`.

## Dependencies

- Every package is pinned to an exact version, never floating. Moving one is a deliberate change.
- `WxKit` is pinned to `0.2.0-preview.5`; its positions are `int`.
- `PublishAot` is true: one `punctum.exe` with nothing beside it. `SelfContained` stays false
  because a self-contained app can't be referenced by the framework-dependent test executable
  (NETSDK1151). `PublishSelfContained` is true, because the SDK refuses a Native AOT publish that
  isn't self-contained (NETSDK1102); it applies only to `dotnet publish`.
- `TextMateSharp` and `TextMateSharp.Grammars` are pinned to `3.0.2`. Their regex engine, GregsEx
  (managed, Oniguruma's syntax), comes through TextMateSharp at the version 3.0.2 depends on and was
  tested against, 0.7.2, with no reference of its own: a TextMateSharp built against one GregsEx can
  break with another (sebastienros/gregsex#56). `TokenizerCompatibilityTests` load every bundled
  grammar and hold the sample sources to TextMateSharp 2.0.5's tokens. GregsEx (MIT) is credited in
  `THIRD-PARTY-NOTICES.md`, since it ships in `punctum.exe`. `./scripts/Test-Publish.ps1` publishes
  and runs `--smoke` from an empty folder.
- `Serilog` `4.4.0`, `Serilog.Sinks.File` `7.0.0` and `Serilog.Formatting.Compact` `3.0.0` publish
  under Native AOT with no warning.
- `Refractor` is pinned to `0.1.0`; under Native AOT it links prism into `punctum.exe` (about 1 MB),
  and the smoke run starts prism with its silent No Speech backend to prove it.
- `UTF.Unknown` is pinned to `2.8.0` in the Engine (MPL-1.1, credited in `THIRD-PARTY-NOTICES.md`); it
  guesses the legacy code page of a file that isn't UTF-8. The code pages themselves come from .NET's
  `CodePagesEncodingProvider`, no package. The smoke run reads a Windows-1251 file to prove both
  under Native AOT.

## Error handling at startup

`Program.Main` returns an `ExitCode` and installs handlers for `AppDomain.UnhandledException`
and `TaskScheduler.UnobservedTaskException`: without them, an exception on a background thread
kills the process with no trace. `Application.UnhandledException` (an exception from an event
handler on the GUI thread) is reported and marked `Handled`, so the event loop goes on. All three
write to the log.

`Main` claims the single instance first, so a second copy hands over its command line and exits
before it logs or reads anything; logging starts next: `LoggingService` (Serilog, configured in code, since configuration
from settings finds sinks by reflection, which Native AOT refuses) writes compact JSON to
`%LOCALAPPDATA%\Oire\Punctum\logs\punctum-<date>.log`, a file a day, 14 kept; Information, Debug in
a Debug build. `AppFolders` holds every folder the app writes to (see "Where the app's files
live").

Utility classes report and degrade; they don't show dialogs and don't call `Application.Exit`.
Deciding to stop is `Program`'s job.

## Versioning

GitVersion owns every version number (`GitVersion.yml`). **Never write a `<Version>` literal
into a `.csproj`.** Every version has four parts, `X.Y.Z.N`:

- A three-part tag `vX.Y.Z` (annotated, "Start development of version X.Y.Z") **opens a
  development cycle**. Every commit after it builds as `X.Y.Z.N`, where `N` is the commit
  distance from that tag.
- The release commit gets a **four-part tag `vX.Y.Z.N`** with exactly the version that commit
  builds as. GitVersion doesn't count from a four-part tag; it only marks the commit.
- The next cycle's three-part tag goes on the next commit, never on the release commit itself.

CI checks out with `fetch-depth: 0` because a shallow clone has no tag history. The SDK is pinned
by `global.json` (feature band, `rollForward: latestPatch`); bump it deliberately, since a new band
can bring new analyzer warnings, which are errors here.

## Tests

Two xunit.v3 projects with AwesomeAssertions, run on Microsoft.Testing.Platform (`global.json`):

- `tests/Punctum.Tests`, the app's, on Windows only: WxKit's GUI-thread harness, and WPF for the UI
  Automation client.
- `tests/Punctum.Engine.Tests`, the Engine's, with no WxKit and no WPF, so it runs on Windows and,
  in CI's `engine-linux` job, on Linux: the user's decision, because the Engine and the Agent must
  be proved on Linux, where the app's tests can't run. Engine code is tested here.

For both:

- Code changes come with tests for the new and changed behavior, success and error paths.
  Interface changes add `AccessibilityInfo` checks for the controls they create.
- A test that can't pass until a later task is written anyway with `Skip = "Until Task N"`.
- **GUI tests** run on CI's `windows-latest`, with no screen reader. Show frames at a fixed size,
  use a few hundred lines rather than 5,000, scroll with `ShowPosition` or `EM_LINESCROLL`, and
  wait with `Gui.WaitUntil`: scrolling this way raises no `SizeChanged`, so the coloring comes
  on `Idle`, as it does after a key or a wheel turn. Every wait fits inside `Gui.Timeout` (10
  seconds) in a Debug build, and a wait that may time out without failing the test (one that
  skips) takes a shorter timeout of its own, so it ends before the test does.
- **Never the foreground.** A test shows its windows with `ShowWithoutActivating`
  (`MainWindowBuilder.ShowInBackground` for a main window), never `Show` or `Raise`, which can take
  the foreground: the user would lose their place, and their keys and clicks would reach the test.
  The focus a test checks is the window's own (`Window.FindFocus`), which `SetFocus` gives a window
  in the background too. Keys go as messages to the test's own windows (`KeyPresser`,
  `DialogCloser`), never through `SendInput`. A modal dialog's test starts `DialogCloser` just
  before showing it: it takes only a window that came after, since a dialog an earlier test
  destroyed can stay on screen until the next idle time, and it fails the test rather than wait
  for ever. A popup menu's test does the same with `PopupMenuCloser`, which ends a menu its key
  left open (`WM_CANCELMODE` to the owner) and fails the test. The harness gives every top-level
  window of the run `WS_EX_NOACTIVATE` (`ForegroundBlocker`), so the system never hands a test's
  window the foreground when the user closes theirs. `KeyPresser` sets the GUI thread's keyboard
  state whole for each key, the keys the test holds down and every other up, never added to what
  the thread had, and `Gui.Run` sets every key up before each body: the thread keeps a key the user
  held when it last had the foreground, and RichEdit reads it.
- **The clipboard is the user's.** A test that pastes, cuts or copies goes through
  `TestClipboard.With`, which retries while another program holds the clipboard and puts back
  everything it held (`ClipboardSnapshot`: every format in global memory; a metafile, a bitmap
  handle, a private format or OLE's `DataObject`, which would point at an object that's gone and
  stall every OLE reader, JAWS among them, for minutes, isn't put back). Each
  step times out within `TestClipboard.Timeout`, and an edit through the clipboard is tried until
  the text changes.
- **With JAWS running.** On the developer's machine, GUI tests and measurements run with JAWS
  running: the maintainer always has it on, so that's the real case, and some findings only show
  with a screen reader there (it was JAWS that reached RichEdit's own UI Automation provider). Don't
  stop it for cleaner numbers; say whether it ran when recording results. CI has no screen reader,
  so its runs are the reference for a sighted user.
- **Silence is checked on both channels** a screen reader hears an edit control through: MSAA
  WinEvents (`WinEventRecorder`, an out-of-context `SetWinEventHook`, created and disposed on the
  GUI thread) and UI Automation events (`UiaEventRecorder`, the managed client, which comes in
  through `<UseWPF>` in the test project only). The UI Automation client never runs on the GUI
  thread: it calls into that thread, so it would deadlock; create, use and dispose it on the test
  thread while the GUI thread runs its loop. Every silence test has control tests beside it that
  prove the recorders hear typing, and hear coloring with RichEdit's own provider handed back
  (`UiaProviderBlocker.Dispose`), so a deaf recorder can't make silence pass. With the provider
  refused, the managed client hears nothing from UI Automation's proxy, typing included, so only
  the WinEvent recorder has a control there (`docs/spikes/coloring.md`).
- **One colorer at a time.** An `EditorPage` with a language runs its own `ColoringController`. A test that colors through a `TextColorizer` of its
  own, or listens to typing, turns the page's coloring off first (`IsColoringOn = false`) or uses a
  bare `Frame` with a `TextCtrl`. Text goes into a page through `ShowText` or `SetText`: text put in
  with the control's `ChangeValue` goes behind the page's tracker, and its next edit then takes
  everything that differs for changed.

## Validation

Before a change is done, these pass:

- `dotnet build Punctum.slnx`
- `dotnet test --project tests/Punctum.Tests`
- `dotnet test --project tests/Punctum.Engine.Tests`
- `dotnet format Punctum.slnx --verify-no-changes`
- `./scripts/Test-Publish.ps1` (publish and smoke run), after a change to packages, interop or
  coloring

`./scripts/Measure-Performance.ps1` measures startup (the window appearing, with an empty session,
a session of several tabs, and a second copy handing over) and coloring against the budgets on the
published build; it isn't in CI, since the numbers depend on the machine. Run it, with JAWS running,
after a change that may make startup or coloring slower, and say how busy the machine was.

## Public repository

The repository will be public. Committed files never name local paths, private repositories or
private tools. Refer to public repositories by their GitHub address.

## Keeping this file short

This file stays under about 40,000 characters. When it grows past that, each area's details move
to `docs/architecture/<area>.md`, and this file keeps a list of those files with one line each.
