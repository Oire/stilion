# Stilion — Repo Conventions

Stilion is a light, fast, accessible code editor for Windows, designed with screen reader users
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
decision), and Stilion keeps a small workaround until a pinned release carries the fix. Phase 1's
plan (`002-local-editor-core.md`, in `docs/plans/` or, once done, `docs/plans/completed/`) lists
each in its "Waiting upstream" section: the issue or pull request, the workaround, and what goes
when the fix lands. Read it before moving a package, and remove what the new release makes moot.

## Where the details are

The details of each area are in `docs/architecture/`, outside this file so that they load only when
needed. They bind as much as this file does: before changing an area's code or tests, read its file in
full.

- `docs/architecture/coloring.md`: colors through `SetStyles`, what coloring must leave alone, the color
  tracker, tokenizing through the view, COM objects and vtables, RichEdit's own UI Automation provider.
  Read it before touching `src/Stilion/Coloring/`, a font or a color of the editor, or any COM interface.
- `docs/architecture/editor.md`: lines and columns (`LineMap`, `Viewport`), pasting and dropping, line
  breaks, subclassing the editor's window. Read it before touching `src/Stilion/Editing/`, `EditorPage`,
  or anything that shows or takes a line, a column or a position.
- `docs/architecture/files-and-session.md`: `IWorkspace`, where the app's own files live, hot exit, the
  command line and the single instance, auto save, changes on disk. Read it before touching
  `src/Stilion.Engine/Workspaces/`, `src/Stilion/Documents/`, `src/Stilion/Services/`, the explorer,
  startup or exit.
- `docs/architecture/localization.md`: the catalogs and glossaries, names of keys, letters, right to left.
  Read it before adding or changing a string, a shortcut or a translation, or showing a name anywhere.
- `docs/architecture/notifications.md`: what is a notification, a dialog or an announcement, posting one, Windows
  notifications, the panel's pages. Read it before telling the user of something new, or touching
  `src/Stilion/Notifications/`, the panel or its pages.
- `docs/architecture/search.md`: ripgrep and where it's found, the tools list and downloading a tool, the search page,
  filter-and-list dialogs, Quick Open, the command palette. Read it before touching `src/Stilion.Engine/Search/`,
  `src/Stilion/Search/`, `src/Stilion/Tools/`, `SearchPane` or `FilterListDialog`, or adding a dialog that filters a list,
  a tool to download, or a command.
- `docs/architecture/updates.md`: finding, checking and installing a new version, what is refused, and how Stilion
  and its installer wait for each other. Read it before touching `UpdateService` and the types beside it,
  `UpdateController`, `UpdateDialog`, or what `installer/stilion.iss` does for `/UPDATE`.
- `docs/architecture/associations.md`: what Windows really does with file associations, the five states of a type, what
  Stilion registers and takes away, what its tests never touch. Read it before touching
  `src/Stilion/Services/Associations/`, `AssociationsSettingsPage`, or a ProgID or an extension in `installer/stilion.iss`.
- `docs/architecture/releasing.md`: installers and releases built by hand, what the installer puts where, the update
  key and its backup, the release notes, why there is no `v1.0.0` tag, the steps of a release. Read it before building
  an installer to give to anyone, tagging, adding a file to the installer, or touching
  `installer/Build-Installer.ps1` and its modules, `CHANGELOG.md` or `changelogs/`.
- `docs/architecture/icon.md`: what the icon and the logo look like, in words, their colors and contrast, how they're
  made and where the icon shows. Read it before touching `src/Stilion/Icon/` or `WindowIcon`, or giving a new kind of window an icon.
- `docs/architecture/testing.md`: GUI tests, windows and keys without the foreground, the clipboard, JAWS
  on the developer's machine, silence checks. Read it before writing or changing a test in
  `tests/Stilion.Tests`.

## Accessibility is load-bearing

The primary maintainer is blind and uses JAWS. This is not a "nice to have": it drives every
UI decision. The target is WCAG 2.2 AA, read through WCAG2ICT, with JAWS and NVDA.

- **Labels:** every input control gets a visible `StaticText` label created **immediately before**
  it; WxKit takes a control's accessible name from the `StaticText` created just before it. Check
  boxes, radio buttons and buttons carry their own label, with a mnemonic: a `StaticText` before
  one doesn't name it on Windows. Lists
  also get `Window.AccessibleName`, with the label's words. Not the editor: `EditorPage` names it after
  its document, and `AccessibleName` tells screen readers of each new name, which JAWS and NVDA say
  when the control has the focus, as a file opens in the blank tab or is saved under a new name. It
  goes through MSAA's Dynamic Annotation instead (`AccessibleNamer`), which says nothing. So does the
  explorer's rename field, which WxKit doesn't wrap in time (wxWidgets/wxWidgets#27580).
- **No WebView2 in Stilion's process.** On Windows 11, once a process has created a WebView2,
  names set through Dynamic Annotation stop showing for every window in it, and screen readers lose
  the editor's name (found in WxKit's CI, trypsynth/wxkit#45). Show HTML, such as a manual or a
  preview, in the user's browser or in another process.
- **Read-only fields** that show a value (the Settings font field) call `EnableFocusFromKeyboard()`,
  so Tab reaches them: wxWidgets leaves a read-only single-line field out of Tab's order otherwise.
- **Keyboard alternatives:** every mouse interaction has a keyboard equivalent. No exceptions.
- **Commands and menus:** every command is an `AppCommand` in the window's `CommandCatalog`, added
  once it works, and the menus are built from it (`MenuBuilder`); the command palette lists it. Every menu and item has a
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
  editor. A command that can't be done says why, once, when its shortcut is pressed (`AppCommand.Refused`);
  its menu item is disabled only while a menu is really open, since Windows drops the shortcut of a
  disabled item.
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
- **Notifications:** what the user may act on later, rather than at once, is a `Notification` posted to the
  app's one `NotificationCenter`, which tells it once: announced, or in a Windows notification while another
  application is in use. Don't announce it too. A question that needs an answer now stays a dialog.
- **Test with a screen reader** before declaring a UI task done; `AccessibilityInfo.Of(window)`
  (role, name and state from MSAA, shipped in the WxKit package) covers what tests can check.

## Localization — WxKit gettext

- Every string the user sees goes through `_()` from the start. Import
  `using static Oire.Stilion.Utils.Translation;`, never WxKit's own `Gettext`: it's the same functions, and keeps
  names whole in right-to-left text. Mark strings with `_`, plurals `_n`, context `_p`, both `_pn`.
- **Every task that adds or changes such a string updates every catalog in the same task**
  (`src/Stilion/po`): `dotnet build src/Stilion -t:WxKitUpdateCatalogs`, the translations, by
  `docs/glossaries/`, then `./scripts/Check-Catalogs.ps1`. No entry stays fuzzy or empty.
- Translators see only the template and the code: a `// TRANSLATORS:` comment just above the call says what each
  placeholder is and what isn't plain from the English. Whole sentences, never pieces joined, and `_p` where one
  word has two senses. The words come from `docs/glossaries/en.json`; `base.json` lists what is never translated.
- Never show an exception's own message: .NET writes it in English. `FailureMessages` says why in Stilion's
  words, and the log gets the exception.
- Never write a key's name in a string: a shortcut goes in through a placeholder, named by `KeyNames.Show`
  (Strg+N in German). In the code, shortcuts are in English.
- In Hebrew the windows are laid out right to left; the editor, and a field that holds code, a file's name,
  patterns or a position, stay left to right (`TextDirection.MakeLeftToRight`). A name shown alone goes through
  `RightToLeftText.Show`, or its control through `TextDirection.ReadLeftToRight`.
- Code that doesn't reference WxKit (the tokenizer, the Engine) gets its own `_` when it first has
  a user-visible string.

## Threading

- Every WxKit member must be called on the GUI thread, or it throws.
- `Application.Post(Action)` marshals work onto the GUI thread from any thread; `await` resumes
  there, because `Application.Run` installs a `SynchronizationContext`.

## Layering

- The projects are App (`src/Stilion`), Engine (`src/Stilion.Engine`) and their tests
  (`tests/Stilion.Tests`, `tests/Stilion.Engine.Tests`). The Agent project comes with Phase 5 (see
  the master plan); don't split into more projects for organization's sake.
- The Engine (`Oire.Stilion.Engine`, `net10.0`, `IsAotCompatible`) holds what the Agent will share
  on Linux: text files (encodings, line endings), change tracking and fuzzy matching (`Engine.Text`),
  `.editorconfig`, ignore rules, searching and listing files with ripgrep (`Engine.Search`), the
  workspace and its file watching. It references no WxKit and nothing
  Windows-only; the app gives it what is Windows' alone (the Recycle Bin) through an interface.
  Its constants live in its own `Utils/Constants`, `ControlText` among them.
- The tokenizer stays in the app, plain .NET with no WxKit reference: coloring happens where the
  text is shown, and the Agent must not carry TextMateSharp and GregsEx. Only the code that
  drives the text control touches WxKit.

## Files, the editor and coloring

The rules most easily broken from outside their area; each is explained, with the rest, in the files above.

- **The user's folders and files go through `IWorkspace`**, even locally; the app's own files use `File`.
- **Every line or column the user sees comes from `LineMap`**, never from RichEdit's line messages, which
  count display lines.
- **Stilion never writes beside `stilion.exe`**, which Program Files doesn't allow: what it keeps or downloads goes
  into the folders of `AppFolders`.
- **Exiting doesn't ask to save**: hot exit keeps every unsaved tab. It asks only when a backup or the
  session can't be kept, and a backup that can't be read is not deleted.
- **Colors and the editor's font go on through `TextCtrl.SetStyles` only** (`TextColorizer`), never
  `SetStyle`, `SetFont` or `SetDefaultStyle`. Coloring leaves the text, the selection, the scroll
  position, undo and the modified flag alone, and is silent to screen readers.
- **Every paste and drop is plain text**, and the text's lines are split at `\n` alone.
- **The clipboard goes through `SystemClipboard`**, and every text field of a dialog calls
  `ClipboardHandler.AttachToField`, so the user is told when another program has it.
- **wxWidgets' own errors go to Stilion's log**, never to its dialog (`WxErrorCollector`): when a call fails, say
  what it means to the user.
- **Every RichEdit editor gets `UiaProviderBlocker`**, attached right after the editor is created.
- **A `[GeneratedComInterface]` declares every method of its header, in order**: a wrong slot crashes or
  silently does something else.

## Code style

`.editorconfig` is authoritative and `dotnet format Stilion.slnx --verify-no-changes` runs in CI, on Linux;
run `dotnet format Stilion.slnx` before pushing.

- File-scoped namespaces; namespaces follow folder names under `Oire.Stilion`.
- Opening brace on the same line; `catch` / `else` / `finally` on the same line as the closing
  brace.
- `public class Foo: Bar`: no space before the colon, one after.
- Four-space indent, LF line endings everywhere but in batch files (`*.cmd`, CRLF), 120-column soft limit.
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
  `using App = Oire.Stilion.Utils.Constants.App;`.

## Layout without a designer

- Sizers only, never pixel positions or fixed control sizes. Sizes and spacing come from `FromDip`
  or `ConvertDialogToPixels`, so they scale with the DPI.
- Labels sit before their fields; dialog buttons go in a `StdDialogButtonSizer`.

## Dependencies

- Every package is pinned to an exact version, never floating. Moving one is a deliberate change.
- `WxKit` is pinned to `0.2.0-preview.7`; its positions are `int`.
- `PublishAot` is true: one `stilion.exe` with nothing beside it. `SelfContained` stays false
  because a self-contained app can't be referenced by the framework-dependent test executable
  (NETSDK1151). `PublishSelfContained` is true, because the SDK refuses a Native AOT publish that
  isn't self-contained (NETSDK1102); it applies only to `dotnet publish`.
- `TextMateSharp` and `TextMateSharp.Grammars` are pinned to `3.0.2`. Their regex engine, GregsEx
  (managed, Oniguruma's syntax), comes through TextMateSharp at the version 3.0.2 depends on and was
  tested against, 0.7.2, with no reference of its own: a TextMateSharp built against one GregsEx can
  break with another (sebastienros/gregsex#56). `TokenizerCompatibilityTests` load every bundled
  grammar and hold the sample sources to TextMateSharp 2.0.5's tokens. GregsEx (MIT) is credited in
  `THIRD-PARTY-NOTICES.md`, since it ships in `stilion.exe`. `./scripts/Test-Publish.ps1` publishes
  and runs `--smoke` from an empty folder.
- `Serilog` `4.4.0`, `Serilog.Sinks.File` `7.0.0` and `Serilog.Formatting.Compact` `3.0.0` publish
  under Native AOT with no warning.
- `Refractor` is pinned to `0.1.0`; under Native AOT it links prism into `stilion.exe` (about 1 MB),
  and the smoke run starts prism with its silent No Speech backend to prove it.
- `NetSparkleUpdater.SparkleUpdater` is pinned to `3.1.0` (MIT, credited in `THIRD-PARTY-NOTICES.md`), for the
  appcast's format and its Ed25519 signatures; it publishes under Native AOT with no warning, and the smoke run
  checks a signature and reads an appcast.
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

`Main` answers `--version`, then claims the single instance, so a second copy hands over its command line and exits
before it logs or reads anything; logging starts next: `LoggingService` (Serilog, configured in code, since configuration
from settings finds sinks by reflection, which Native AOT refuses) writes compact JSON to
`%LOCALAPPDATA%\Oire\Stilion\logs\stilion-<date>.log`, a file a day, 14 kept; Information, Debug in
a Debug build. `AppFolders` holds every folder the app writes to (see
`docs/architecture/files-and-session.md`).

Utility classes report and degrade; they don't show dialogs and don't call `Application.Exit`.
Deciding to stop is `Program`'s job.

## Versioning

GitVersion owns every version number (`GitVersion.yml`). **Never write a `<Version>` literal
into a `.csproj`.** Every version has four parts, `X.Y.Z.N`:

- A three-part tag `vX.Y.Z` (annotated, "Start development of version X.Y.Z") **opens a
  development cycle**. Every commit after it builds as `X.Y.Z.N`, where `N` is the commit
  distance from that tag.
- The first cycle has no such tag: `next-version` in `GitVersion.yml` stands in for it. **Never make `v1.0.0`**: `N`
  would start again from 0, and installed copies would refuse every later build (`docs/architecture/releasing.md`).
- The release commit gets a **four-part tag `vX.Y.Z.N`** with exactly the version that commit
  builds as. GitVersion doesn't count from a four-part tag; it only marks the commit.
- The next cycle's three-part tag goes on the next commit, never on the release commit itself.

CI checks out with `fetch-depth: 0` because a shallow clone has no tag history. The SDK is pinned
by `global.json` (feature band, `rollForward: latestPatch`); bump it deliberately, since a new band
can bring new analyzer warnings, which are errors here.

## Tests

Two xunit.v3 projects with AwesomeAssertions, run on Microsoft.Testing.Platform (`global.json`):

- `tests/Stilion.Tests`, the app's, on Windows only: WxKit's GUI-thread harness, and WPF for the UI
  Automation client.
- `tests/Stilion.Engine.Tests`, the Engine's, with no WxKit and no WPF, so it runs on Windows and,
  in CI's `engine` job, on Linux: the user's decision, because the Engine and the Agent must
  be proved on Linux, where the app's tests can't run. Engine code is tested here.

For both:

- Code changes come with tests for the new and changed behavior, success and error paths.
  Interface changes add `AccessibilityInfo` checks for the controls they create.
- A test that can't pass until a later task is written anyway with `Skip = "Until Task N"`.
- **Run the app's tests through `./scripts/Test-App.ps1`**, not `dotnet test`: it puts their windows on hidden
  desktops, where they don't flash on the screen or disturb the maintainer's screen reader, away from the
  user's clipboard. CI runs them through it too.
- **Never count on time**: a test passes on a computer as slow as it likes. Wait for the state the next line needs
  (`Gui.WaitUntil`), hold what must not be over yet, and fire the timers yourself (`ManualDelayTimer`).
- **Never take the foreground**: show windows with `ShowWithoutActivating`, send keys as messages to the
  test's own windows, never through `SendInput`.
- **The clipboard is the user's**: a test uses it only through `TestClipboard.With`, which puts it back.
- **Leave JAWS running** on the developer's machine, and say whether it ran when recording results.
- Interface and coloring changes keep the silence tests passing, on both MSAA and UI Automation.

How to write each of these is in `docs/architecture/testing.md`.

## Validation

Before a change is done, these pass:

- `./scripts/Get-Ripgrep.ps1`, once for each clone or worktree and again when `src/Stilion/Tools/tools.json`
  moves ripgrep: the tests that search fail without it, and never skip
- `dotnet build Stilion.slnx`
- `./scripts/Test-App.ps1`, the app's tests
- `dotnet test --project tests/Stilion.Engine.Tests`
- `dotnet format Stilion.slnx --verify-no-changes`
- `./scripts/Check-Catalogs.ps1`, after a change to a string
- `./scripts/Test-Publish.ps1` (publish and smoke run), after a change to packages, interop or
  coloring
- `./installer/Build-Installer.ps1 -AllowDirty`, after a change to the installer; then
  `./installer/Test-Installer.ps1`, which really installs on the computer, only once its user has agreed

`./scripts/Measure-Performance.ps1` measures startup (the window appearing, with an empty session,
a session of several tabs, and a second copy handing over), coloring and search against the budgets on the
published build; it isn't in CI, since the numbers depend on the machine. Run it, with JAWS running,
after a change that may make one of them slower, and record the numbers in `docs/measurements.md`, with how busy the
machine was.

## Public repository

The repository will be public. Committed files never name local paths, private repositories or
private tools. Refer to public repositories by their GitHub address.

## Keeping this file short

Detail about one area goes into its file in `docs/architecture/`, never here: this file gets a line only
for a rule that applies across the codebase, or that is easily broken from outside its area. A new area
gets a file of its own and a line in "Where the details are", saying what it holds and when to read it. A
change that makes any of these files wrong updates it in the same change.
