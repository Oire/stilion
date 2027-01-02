# File associations

## Overview

Stilion's installer registers it in "Open with", but nobody can make Stilion open their code files without finding their
way through Windows' settings. This adds a File Associations page to Stilion's Settings, where the user chooses kinds of
files, and an offer at the end of the installation that opens this page.

It comes after Phase 3 (`completed/004-navigation-and-search.md`) and before large files in parts (`009-large-files.md`), as a pull
request of its own.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding.

## Done when

- [x] Settings has a File Associations page that shows, for each kind of file, whether Stilion opens it now, and changes it
- [ ] a type no other program is registered for opens in Stilion once its box is checked and the dialog applied; for one that
  another program is registered for, Windows asks, with Stilion in its list; one the user chose a program for stays as
  it is, and the page says so
- [x] unchecking takes away what Stilion registered, and nothing else; for a type the user gave Stilion in Windows, the page
  says that only Windows' settings can change it
- [x] pressing OK or Apply on a page the user didn't touch changes nothing and asks nothing
- [ ] the installer's last page offers "Choose which files Stilion opens", which opens that page; a silent installation and an
  update never do, and installing changes no association
- [ ] uninstalling takes away every registration Stilion made, and nothing of another program's
- [ ] the page works by keyboard alone, and the user has heard it with JAWS and NVDA
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Stilion.slnx`
- test: `./scripts/Test-App.ps1`
- Engine tests: `dotnet test --project tests/Stilion.Engine.Tests`
- format check: `dotnet format Stilion.slnx --verify-no-changes`
- catalogs: `./scripts/Check-Catalogs.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- installer: `./installer/Build-Installer.ps1 -AllowDirty`, then `./installer/Test-Installer.ps1`, which really installs, refuses
  to run while Stilion is installed, and runs only once the computer's user has agreed

## Context

### Read first

- `CLAUDE.md`, above all accessibility, localization and constants; from `docs/architecture/`: `localization.md`,
  `testing.md`, `files-and-session.md` (the command line and the single instance), `releasing.md` (the installer),
  `updates.md` (what an update runs), and `coloring.md` for its rules on COM interfaces, before `QueryCurrentDefault`.

### What there is

- `installer/stilion.iss`: `[Registry]` with "Open with Stilion" for File Explorer's menu (a task, off by default) and, from
  Phase 3's last commits, Stilion's entry in Open with, for everyone or for one user, as it's installed (`HKA`), with no
  task to leave it out. It changes no default and no extension's own key. All of it is under
  `Software\Classes\Applications\stilion.exe`, which the uninstaller deletes whole:
  - the value `FriendlyAppName`, "Stilion Code Editor", the exe's own description (`AssemblyTitle`)
  - `DefaultIcon`, its default value `{app}\stilion.exe,0`
  - `shell\open\command`, its default value `"{app}\stilion.exe" "%1"`
  - `SupportedTypes`, an empty value for each extension of `OpenWithTypes`, at the top of the script: the kinds of the
    Decisions below and those left out of them, but for `.sln` and `.slnx`, which are left to Visual Studio. "And the
    like" is `.fsproj`, `.vbproj` and `.vcxproj`. It's written again whole by each installation
- `[Setup]` has `ChangesAssociations=yes`, so File Explorer reads all of it again after installing and uninstalling.
- Windows makes the same key by itself, under `HKEY_CURRENT_USER` and with `shell\open\command` alone, once the user picks
  `stilion.exe` in Open with. It stays after an installation for everyone is uninstalled. `Test-Installer.ps1` tells it by
  its missing `FriendlyAppName`, saves it and puts it back.
- `src/Stilion/Ui/Dialogs/SettingsDialog.cs` and `Ui/SettingsPages/`: a page derives from `SettingsPanel`, which has only
  `Check()` and `WriteTo(AppSettings)`. All pages are made as the dialog opens. OK and Apply go through `Apply`, for every
  page each time.
- `src/Stilion/Program.cs` hands the command line over only when it holds paths; `Services/CommandLineRouter.cs` sends a folder
  and paths, and an empty list means "bring the window forward". `MainWindow.CanShowDialog` says whether one is open.
- `InstallerStarter.IsInstalledForUser` and `ReadUserFolder` tell an installation for one user; nothing tells one for everyone.
- `GrammarCatalog`: the languages Stilion colors, with their extensions, on the GUI thread; the user's imported ones too.
- `installer/Test-Installer.ps1` with `installer/tests/TestSteps.ps1`, which knows by name each trace an installation leaves.

### What Windows allows

From Microsoft's documentation, read on 2026-12-30:

- "The choice of default should be user driven." Since Windows 8, only `QueryCurrentDefault` works of
  `IApplicationAssociationRegistration`. It gives a ProgID, and not whether the user chose it.
- `ms-settings:defaultapps?registeredAppMachine=<name>` (installed for everyone) and `registeredAppUser=<name>` (for one user)
  open Stilion's own page in Windows' Settings, from Windows 11 21H2 and 22H2 with the updates of April 2023. The name is
  Stilion's value in `Software\RegisteredApplications`. For older versions the documentation says nothing.
- That page needs `Capabilities` with `ApplicationDescription`, `FileAssociations`, and ProgIDs of Stilion's own.
- The default value of `Software\Classes\.<extension>` counts only if its ProgID is registered; otherwise it's ignored.
- After a change, `SHChangeNotify` with `SHCNE_ASSOCCHANGED`.

What it doesn't say, Task 1 finds out.

### Decisions already made (do not revisit)

The user's, of 2026-12-30:

- Stilion offers associations after the installation, as 7-Zip and WinRAR do, and in Settings.
- It comes before large files in parts.

This plan's:

- **One list, in Stilion**, which the installer opens. The installer has no list of its own to keep the same and to
  translate, and Stilion's page is tested with screen readers.
- **A tree with check boxes** (the user's decision, of 2026-12-31): the kinds are branches, with their extensions under them.
  Checking a kind checks all its extensions, and unchecking it unchecks them all. A kind is **partly checked** when some of
  its extensions are checked and some aren't, and changes at once as they do. Space on a partly checked kind checks it all, or
  unchecks it once every type of it that can be changed here is checked; the user can't choose the part state itself. There's
  no Select All, which would invite taking everything at once.
- **The check boxes are Windows' own** (the user's decision, of 2027-01-01, by ear): `TVS_EX_PARTIALCHECKBOXES`, set with
  `TVM_SETEXTENDEDSTYLE` before the tree has any item, and never with `TVS_CHECKBOXES`. The states are 1 for unchecked, 2 for
  checked and 3 for partly checked; wxWidgets' `SetItemState` counts from 0. Pictures of Stilion's own (`SetStateImages`) and
  the state in the item's words are out: see Task 1's results.
- **A field, "Other file types"**, takes any the user types, for what no kind has. No string of the interface calls the end
  of a file's name an extension (decided on 2027-01-01), since the glossary keeps the word for VS Code's extensions.
- **The kinds**, fifteen branches in this order (the user agreed to about so many on 2026-12-31), and only these:
  - Plain text and logs: `.txt`, `.log`
  - Markdown and other markup: `.md`, `.markdown`, `.adoc`, `.textile`, `.om`
  - Settings and data: `.json`, `.jsonc`, `.yaml`, `.yml`, `.toml`, `.ini`, `.cfg`, `.conf`, `.properties`, `.editorconfig`
  - XML: `.xml`, `.xsd`, `.xsl`, `.xslt`, `.xaml`, `.axaml`, `.opml`, `.xlf`, `.xliff`, `.wsdl`, `.config`, `.resx`
  - SQL and patches: `.sql`, `.diff`, `.patch`
  - C#: `.cs`, `.csx`
  - F# and Visual Basic: `.fs`, `.fsx`, `.vb`
  - C and C++: `.c`, `.h`, `.cpp`, `.hpp`, `.cc`, `.cxx`, `.hxx`
  - Java, Kotlin and Scala: `.java`, `.kt`, `.kts`, `.scala`
  - Rust and Go: `.rs`, `.go`
  - PHP: `.php` (Blade's `.blade.php` too, since Windows sees only the last part of a name)
  - Web styles and scripts: `.css`, `.scss`, `.less`, `.jsx`, `.tsx`, `.mjs`, `.cjs`
  - Web templates: `.twig`, `.latte`, `.hbs`, `.pug`, `.ejs`, `.cshtml`, `.razor`
  - Scripting languages: `.sh`, `.psm1`, `.psd1`, `.rb`, `.lua`, `.pl`, `.r`, `.pyi`
  - Other languages: `.swift`, `.dart`, `.hs`, `.ml`, `.ex`, `.exs`, `.erl`, `.nim`, `.zig`
- **Left out, and only in Open with**:
  - what a double click runs: `.bat`, `.cmd`, `.reg`, `.vbs`, `.wsf`, `.js` (Windows Script Host), `.py` and `.pyw` (Python),
    `.ps1`
  - what people see in a browser, a viewer or a player: `.html`, `.htm`, `.xhtml`, `.svg`, `.xspf` (the user's decision, of
    2026-12-31, for HTML and for XSPF playlists)
  - what opens a whole project elsewhere: `.csproj` and the like, but not `.sln` and `.slnx`, left to Visual Studio
  - `.ts`, which is a video as often as TypeScript
- **Some of these have no grammar yet** and open as plain text, until one is bundled or the user imports it: `.textile`, `.om`,
  `.twig`, `.latte`, `.config` and `.resx`. `.config` and `.resx` are XML: Task 2 has them colored as XML, if that's a small change.
- **Each kind has a ProgID of its own**, so File Explorer's Type column, which screen readers read, says "C# source
  file" rather than the same words for everything.
- **Other file types** are typed with spaces or commas between them, with or without the dot. They share one ProgID, and are read
  back from Stilion's list of what it registered, so the field shows them again. What Windows itself runs (`.exe`, `.com`,
  `.bat`, `.cmd`, `.msi`, `.scr`, `.lnk` and the like) is refused in a sentence; the other types left out above may be typed,
  since the user then means it. The five states hold for these as for the rest.
- **Windows asks, not Stilion** (the user's decision, of 2027-01-01, after Task 1's results): checking a type only adds Stilion
  to the programs registered for it, `OpenWithProgids` under `HKEY_CURRENT_USER`. **The default value is never written**, since
  Windows ignores it as soon as another program is registered, and doesn't need it when none is.
- **Five states, for each extension**, and what checking its box does:
  - Stilion opens it, being the only one registered: nothing to do
  - Stilion opens it, because the user chose it in Windows: nothing to do. `Applications\stilion.exe`, which "Open with, Always"
    uses, counts as Stilion too
  - no program: Stilion is registered, and opens it from then on
  - another program is registered, but the user didn't choose it: Stilion is registered, and Windows asks at the next such file.
    The page says so beforehand
  - the user chose another program: nothing is registered, and the page says that only Windows' settings can change it
- **A type is checked** when Stilion is registered for it or opens it, so also while Windows has still to ask. One the user
  chose another program for is unchecked, even if Stilion is still registered for it, because Stilion doesn't open it
  (decided on 2027-01-01). It can't be changed on the page.
- **The installer registers nothing for an extension**, neither in `OpenWithProgids` nor in `Capabilities`: either makes Windows
  ask about files that opened without a question before. Its ProgIDs, which no extension names yet, disturb nothing.
- **Stilion never works around the user's choice in Windows**: whether there is one is read, never written.
- **The state is Windows'**, read as the page is first chosen; Stilion's settings file keeps none of it.
- **Nothing is replaced, so nothing is kept or given back.** Stilion's own list of what it registered is its
  `Capabilities\FileAssociations` under `HKEY_CURRENT_USER`, with the checked types alone, which Windows' page for Stilion
  needs anyway. The page reads the "Other file types" from it, and the uninstaller what to take away.
- **Only extensions the user changed are applied**, each on its own; a kind has no state of its own to apply.
- **Associations are the user's**, written under `HKEY_CURRENT_USER`, also when Stilion is installed for everyone. The ProgIDs
  are the installer's, the capabilities Stilion's.
- **Nothing is preselected.** Opening the page or installing changes nothing until the user checks a box.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests, success and error paths; interface changes add `AccessibilityInfo` checks and captured
  announcements.
- **Tests never touch the user's associations**: every test that makes a Settings dialog gives it a fake association service,
  and the few that need the real registry use extensions and ProgIDs made up for them, removed at the end.
- A task that adds or changes a string translates it in every catalog, and in the installer's six languages, in the same task.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.
- **A gap in WxKit or wxWidgets goes upstream as a pull request** (the user's wish, of 2026-12-31). First search that
  project's open issues and pull requests, wxWidgets' above all, which has many open, for the same thing; if it's there, name
  it here rather than send another. Stilion keeps a small workaround until a pinned release has the fix, and this plan lists
  it under "Waiting upstream".

## Implementation steps

### Task 1: Find out what Windows really does

⚠️ Done in the main session with the user, not by a subagent: some steps show something on their desktop, and the result may
change the rest of the plan.

#### Files
- Modify: this plan

#### Steps
- [x] with made-up extensions and ProgIDs, under `HKEY_CURRENT_USER` unless said otherwise, find out what opens the file, and
  what `QueryCurrentDefault` answers:
  - Stilion alone in `OpenWithProgids`, with no default: does registering alone change anything?
  - the default value alone; the same with another program in `OpenWithProgids`; does Windows ask the first time?
  - a default for the user over another for everyone
  - a default for the user whose ProgID is missing, over a good one for everyone: which opens?
- [x] how to tell a choice of the user's from a registered default (`Explorer\FileExts\.<extension>\UserChoice`, and what newer
  versions of Windows add), by reading alone
- [x] whether a new registration makes Windows say that a new program can open a type the user has already chosen one for, and
  whether Stilion shows in Open with twice
- [x] what the `ms-settings` addresses do on this version of Windows
- [x] **a trial of the tree, by ear**, on 2027-01-01, with JAWS 2027 and NVDA: three trees of three kinds, with Space
- [x] the trial also records what MSAA gives for the three states, which Task 4's tests then hold
- [x] everything made for the trial is removed, and the results are written here
- [x] if the default value doesn't make Stilion the default, **stop**: the page would then only show what Stilion opens, with a
  button for Windows' settings, and the user decides whether that's worth having before Task 2

#### Results: what opens a file

⚠️ **This changed the plan: see the Decisions.** Tried on 2027-01-01 on Windows 11, build 26300.9974, with
made-up extensions and two made-up programs, A and B, under `HKEY_CURRENT_USER` alone, with no choice of the user's. "Asks" means
that Windows shows its question which program to use, and `QueryCurrentDefault` answers 0x80070483, no association.

- A in `OpenWithProgids`, no default: A opens it. Registering alone is enough when nobody else has.
- default A, with nothing or only A in `OpenWithProgids`: A opens it.
- default A, with B in `OpenWithProgids`, whether A is there too or not: **asks**. The default counts for nothing.
- A and B in `OpenWithProgids`, no default: asks.
- a default whose ProgID is missing, with A in `OpenWithProgids`: A opens it.
- default A, which had opened the file before, then B registered: asks. So **registering Stilion for a type that one other
  program opens, without the user's choice, makes Windows ask at the next file**, though no default was changed.
- No case made Windows write a `UserChoice` key. Opening a file left `<ProgID>_<extension>` in
  `Software\Microsoft\Windows\CurrentVersion\ApplicationAssociationToasts`, which the tests remove too.

On the user's computer, of the 80 extensions of the kinds: 29 have a choice of the user's, 37 have other programs registered, and 14
have none, so a default of Stilion's would work for those 14 alone.

**`Capabilities` with `RegisteredApplications`, and nothing else**, makes Windows ask too, for a free type and for types that B
had opened silently just before, though `QueryCurrentDefault` still answers B there. So an installer that registers them
disturbs how files open.

**`Applications\<program>.exe` with `SupportedTypes`**, as the installer has it since Phase 3, is harmless: B still opens its
types without a question, and a free type asks as it did before.

**`ms-settings:defaultapps?registeredAppUser=<name>`** opens the program's own page, with a button for each extension of its
`Capabilities`. The user found it usable with JAWS, but awkward (2027-01-01).

**No API sets a default**, by Microsoft's documentation, read on 2027-01-01: "As of Windows 8, the only functionality of this
interface that is supported is QueryCurrentDefault" (`IApplicationAssociationRegistration`), and since Windows 10 "the Open
With dialog box can no longer be used to change the default program used to open a file extension" (`SHOpenWithDialog`).

Not tried, and not needed by the Decisions: a registration for everyone (`HKEY_LOCAL_MACHINE`), which the installer doesn't make
for any extension, and a new registration for a type the user has already chosen a program for, which Stilion leaves alone.
How Windows' question sounds wasn't tried by ear either: it's Windows' own window.
Whether Stilion shows twice in Open with, by its `Applications` entry and by a ProgID, wasn't tried here: it shows once (Task 4).

#### Results: the tree

- **Windows' check boxes** (chosen): MSAA gives each item the role `ROLE_SYSTEM_CHECKBUTTON` (0x2C), and the state
  `STATE_SYSTEM_CHECKED` (0x10), `STATE_SYSTEM_MIXED` (0x20) or neither. JAWS says the state as an item is reached and as Space
  changes it, "partially checked" too, and still says open, closed and the position.
- **State images**: the role is `ROLE_SYSTEM_OUTLINEITEM`, and MSAA has no state for the boxes. NVDA is right all the same, since
  it reads the image's number. JAWS says the state as an item is reached, but nothing as Space changes it.
- **The state in the item's words**: refused by the user, since it's awkward for everyone who sees it.
- **JAWS says the state twice** as the user moves through the tree, with Windows' check boxes and with state images alike. Its
  default scripts seem to cause it: `SayTreeViewItem` says the item's value, which has the state in it already, then the state
  by itself. Stilion does nothing about it; it's for Freedom Scientific.
- In all of them each change raises `EVENT_OBJECT_STATECHANGE` for each item changed.
- The tree would cycle through all three states by itself on Space. Handling the key in both `KeyDown` and `CharTyped` stops
  that, and each press then counts once. **Clicks weren't tried**: Task 4 finds out what a click on a box does, and keeps the
  user from choosing the part state with it.
- **Not settled**: UI Automation. .NET's UI Automation client found no toggle pattern on the items of any of the trees, which may be that
  client's own doing. Narrator wasn't tried.

### Task 2: Register Stilion's kinds of files in the installer

#### Files
- Create: `src/Stilion/Services/Associations/FileKind.cs`, `FileKindCatalog.cs`
- Modify: `installer/stilion.iss`, `installer/Languages/Custom.*.isl` (six), `installer/tests/TestSteps.ps1`,
  `installer/Test-Installer.ps1`, `installer/README.md`
- Create: `tests/Stilion.Tests/Services/Associations/FileKindCatalogTests.cs`; modify `InstallerScriptTests.cs`,
  `InstallerTestStepsTests.cs`
- Modify too: `src/Stilion/Utils/Constants/App.cs`, `src/Stilion/Coloring/GrammarCatalog.cs` and its tests, the catalogs, the
  glossaries, `docs/architecture/releasing.md`

#### Steps
- [x] `FileKindCatalog` holds exactly the Decisions' kinds, with translated names
- [x] the installer registers a ProgID for each kind, with its type's name in the installer's language, its icon and its
  "open" command, and nothing for any extension
- [x] the uninstaller deletes these ProgIDs; `[Setup]` has `ChangesAssociations=yes` already
- [x] tests: the installer's ProgIDs are the catalog's kinds; no extension twice, and none the Decisions leave out; Stilion colors each,
  but for plain text and the ones the Decisions name
- [x] the installer's test knows the new traces, for one user and for everyone, and that installing registers no extension
- [x] validation commands pass (`Test-Installer.ps1` has the new checks, but wasn't run: it really installs, and waits for the
  user's agreement)

#### Results
- The ProgIDs are `Oire.Stilion.` and the kind, such as `Oire.Stilion.CSharp` (`App.ProgIdPrefix`, `FileKindCatalog`).
- The one that the other extensions share, `Oire.Stilion.OtherExtensions` (`FileKindCatalog.OtherProgId`), is registered
  too, since the ProgIDs are the installer's. Its type's name is "Text or code file".
- A type's name is the installer's own message, in the singular: "C# source file", where the kind's name is "C#".
- `.config` and `.resx` are colored as XML. Of the kinds' extensions, only `.txt`, `.textile`, `.om`, `.twig` and `.latte`
  have no grammar.

### Task 3: Read and change associations

#### Files
- Create: `src/Stilion/Services/Associations/AssociationService.cs`, `IAssociationRegistry.cs`, `WindowsAssociationRegistry.cs`,
  `AssociationState.cs`, `src/Stilion/Services/InstalledCopy.cs`
- Modify: `src/Stilion/Services/InstallerStarter.cs`, `installer/stilion.iss`, `installer/tests/TestSteps.ps1`
- Create: `tests/Stilion.Tests/Services/Associations/AssociationServiceTests.cs`, `WindowsAssociationRegistryTests.cs`
- Create too: `FileAssociation.cs`, `AssociationChanges.cs`, `IApplicationAssociationRegistration.cs` and `NativeMethods.cs`
  beside them, `src/Stilion/Services/InstallationScope.cs`, `src/Stilion/Utils/Constants/AssociationQuery.cs` and
  `ShellChange.cs`; in the tests `FakeAssociationRegistry.cs` and `InstalledCopyTests.cs`
- Modify too: `App.cs`, `HResult.cs`, `src/Stilion/Smoke.cs`, `installer/Test-Installer.ps1`, `installer/README.md`,
  `docs/architecture/releasing.md`, the catalogs, and the tests of the installer, its script and the smoke check

#### Steps
- [x] the five states, with the other program's name
- [x] registering Stilion for a type and taking that away, by the Decisions' rules, with Stilion's list and its value in
  `RegisteredApplications`, which goes with the last type; the shell is told once after all changes; a refused write is
  logged and reported for its types, and the others go on
- [x] `InstalledCopy`: whether this copy is the one installed, for one user or for everyone, from what `InstallerStarter` reads
  now; any other copy, such as a build, changes nothing
- [x] the uninstaller takes away what Stilion's list names, so types a later version drops are covered: the value
  (`OpenWithProgids` belongs to other programs too), and a key only if it's empty. When another installation of Stilion still
  registers the ProgIDs, it leaves them. It runs as whoever gave the administrator's password, which may be another user:
  `installer/README.md` says what then stays
- [x] tests: each state, registering and taking away; another program's entries for the same extension untouched; access denied;
  not installed; the installer's test proves the uninstaller's part with a made-up extension
- [x] validation commands pass (`Test-Installer.ps1` has the new checks, but wasn't run: it really installs, and waits for the
  user's agreement)

#### Results
- **The page's service** is `AssociationService(IAssociationRegistry, InstallationScope)`. `Read(extensions)` gives a
  `FileAssociation` for each: its `State`, `IsRegistered`, `Program` (the other program's name, null when Windows has none),
  `IsChecked` and `IsChosen`. `Apply(added, removed)` gives `AssociationChanges`: `Done`, `LeftToWindows` and `Failed`.
  `ReadOtherExtensions()` is what the field shows, and `CanChange` is false for a copy that isn't installed. `Apply` must be
  called on the GUI thread, since it translates Stilion's description. Tests use `FakeAssociationRegistry`.
- **The user's choice** is in `UserChoiceLatest\ProgId` on this Windows, often with the older `UserChoice` beside it. On
  the user's computer 20 types had only the newer one, and where the two differed, for 7, `QueryCurrentDefault` gave the
  newer one each time. So it's read first.
- **`QueryCurrentDefault` alone doesn't say whether Windows asks**, so the programs registered are read too: the extension's
  default value and `OpenWithProgids`, for the user and for everyone, and every program's `Capabilities`. ProgIDs that
  don't exist are left out.
- **Once the user chose another program**, as they may when Windows asks about a type Stilion was registered for, the type is
  unchecked, by the Decisions, though Stilion stays registered for it (`IsRegistered`). `Apply` could still take that away, but
  the page never asks for it; registering it is left to Windows. One the user chose Stilion for isn't taken away.
- A type that can't be read is taken for another program's without a name, and a change of it fails and is reported.
- Asked about a type it has no key for, Windows makes an empty one in the user's `FileExts`. It's Windows' own, and stays.
- The uninstaller's code is compiled, but has never run: `Test-Installer.ps1` checks it, for one user with the made-up
  types, and for everyone that another installation's types stay.

### Task 4: The File Associations page

#### Files
- Create: `src/Stilion/Ui/SettingsPages/AssociationsSettingsPage.cs` and its tests
- Create too: `AssociationTree.cs`, `AssociationToggle.cs`, `FileKindNode.cs`, `FileTypeNode.cs` and `TreeCheckState.cs` beside
  it, `src/Stilion/Ui/TreeHitTest.cs`, `src/Stilion/Services/Associations/FileTypeParser.cs` and its tests
- Modify: `src/Stilion/Ui/SettingsPages/SettingsPanel.cs`, `src/Stilion/Ui/Dialogs/SettingsDialog.cs`,
  `src/Stilion/Ui/MainWindow.cs`, `src/Stilion/Program.cs` and `SharedServices.cs`, and in the tests
  `MainWindowBuilder.cs`, `WindowCatalog.cs`, `LabelFitTests.cs`, `SettingsDialogTests.cs`
- Modify too: `FileAssociation.cs`, `AssociationService.cs`, `TreeView.cs` of the constants, `Ui/NativeMethods.cs`, `Smoke.cs`,
  `ColoringMeasurer.cs`, the catalogs and the glossaries, and the tests that make a main window themselves

#### Steps
- [x] a tree labeled "Files Stilion opens", its `AccessibleName` the same words, collapsed at first, the first kind selected. A
  kind's text is its name alone, such as "C and C++"; an extension's is the extension with the program that has it now, if
  that isn't Stilion, such as ".cs, Visual Studio", checked or not. Extensions read left to right in Hebrew
- [x] Space changes the selected item, as does a click on its box; arrows, letters and Enter do what they do in any tree.
- [x] a kind's state follows its extensions at once, and nothing but the item the user is on is announced
- [x] the field "Other file types", after the tree, left to right in Hebrew, with `ClipboardHandler.AttachToField`; what can't be
  an extension, or what Windows runs, is told on OK and Apply, with the focus back in the field
- [x] the boxes are Windows' own, by the Decisions; a click on a box does what Space does, and never chooses the part state
- [x] a type the user chose a program for in Windows can't be changed here: Space on it, and on a kind for such a type in it,
  says why in a sentence, once, and the kind's other types change
- [x] applying comes after the settings are saved, for the extensions the user changed. When Windows will ask about some of
  them, the page says so in a sentence before, not in a dialog for each. "Settings applied." is said only when nothing was
  left out; Cancel doesn't undo what Apply did
- [x] a button, "Windows' Default Apps...", that opens Stilion's page there, or the general one where Windows has none
- [x] coming back to the dialog, the extensions the user hasn't changed are read again before the focus returns; the changed
  ones, the selected item, what's expanded and the focus stay
- [x] a copy that isn't installed: the tree and the field are disabled, and a line above them says why
- [x] tests: MSAA names, roles and states, the third one included, and its keys; an untouched page writes and asks nothing; OK
  right after Apply writes nothing; the sentences about Windows' question and the user's choice; a click on a box; coming
  back with an unapplied change
- [x] validation commands pass

#### Results
- **A click on a box**, left to Windows, goes through the three states, the part state among them, at each click and at the
  second of two quick ones, and doesn't select the item. So the tree takes both itself, finds the box with `TVM_HITTEST`,
  selects the item, and does what Space does. WxKit 0.2.0-preview.7 has an event for it after all, `StateImageClicked`, but it
  didn't come for clicks sent as messages, which changed the box all the same, so it isn't used.
- **Nothing is selected until the tree has the focus**; Windows then selects the first kind. Selected earlier, screen readers
  would be told that it has the focus as the user comes to the page.
- **A kind with types only Windows changes** is unchecked by Space once all its other types are checked: otherwise it would stay
  partly checked for ever, and the kind could never be unchecked as a whole.
- **That Windows asks** is a sentence under the tree, always there, and announced the first time a type is checked that
  another program is registered for, once for as long as the dialog is open. So there's no question, and `QuestionButtons`
  has nothing new. No item says it too: the user finds such words in items awkward (2027-01-02). Why a type stays as it is
  takes that sentence's place until the next change, or comes before it when both are true of a kind, and is announced each
  time. A type typed in the field has it announced as it's applied.
- **A type of a kind typed in the field** is checked in the tree as it's applied, and leaves the field.
- **What applying left out**, a typed type the user chose a program for, or one Windows refused, is told in one message box
  after the settings are saved, for OK as for Apply. The boxes then show what Windows has.
- **A copy that isn't installed** also announces its line each time the page is chosen, since neither the line nor the disabled
  tree can have the focus. The button for Windows' settings works there too.
- **Open with shows one Stilion**: with a made-up program, type and ProgID, Windows' own list of the programs for a type
  (`SHAssocEnumHandlers`) had the program once, whether its `Applications` entry, its ProgID or both named it. Seen in that
  list alone, not in the Open with window.
- **MSAA's default action** of an item opens or closes it, and UI Automation has no toggle pattern for it, so no program that
  reads the screen changes a box behind Stilion's back.
- In Hebrew the whole tree reads left to right, as the explorer does, so the kinds' names do too.

### Task 5: The offer at the end of the installation

#### Files
- Modify: `src/Stilion/StartupOptions.cs`, `src/Stilion/Program.cs`, `src/Stilion/Utils/Constants/CommandLine.cs`,
  `src/Stilion/Services/CommandLineRouter.cs`, `src/Stilion/Ui/MainWindow.cs`, `src/Stilion/Ui/Dialogs/SettingsDialog.cs`,
  `installer/stilion.iss`, `installer/Languages/Custom.*.isl`, `installer/Test-Installer.ps1`, and their tests
- Modify too: `src/Stilion/Ui/NativeMethods.cs`, the catalogs, `docs/architecture/files-and-session.md`

#### Steps
- [x] `--file-associations` opens Settings on that page. It reaches a running copy in a new form of the message; an older copy
  that can't read it brings its window forward, as for any other. When a dialog is open there, the window comes forward
  and says why the page didn't open
- [x] the installer's last page has "Choose which files Stilion opens", unchecked, beside "Launch Stilion"; both checked open one
  window. It runs as the user who installs, not as administrator, and not after a silent installation or an update
- [x] tests: the option alone, with files, handed over, and with a dialog open; the script's entry and its flags
- [x] validation commands pass (`Test-Installer.ps1` has a new check, but wasn't run: it really installs, and waits for the
  user's agreement)

#### Results
- **The message** of a copy with the option starts with `stilion-file-associations-1` in place of `stilion-open-1`, which stays
  for every other command line. So an older copy still reads those, and brings its window forward for this one.
- **The dialog holds up nothing**: what another copy hands over while it's open still opens, behind it.
- **A window with a dialog open** took the focus from the dialog as it came forward, for any command line, and no key did
  anything there. The dialog comes forward now, and the window with it. This matters when both boxes are checked and the
  copy with the option is the first to start.
- **With a dialog open**, Settings included, "The File Associations page can't open while another dialog is open. Close it, then
  choose Settings on the File menu." is announced, and shown on the status bar.
- The dialog opens with the focus in the list of pages, on File Associations. The page reads what Windows has once the
  dialog is shown, so what it announces isn't lost in what the screen reader says of a new dialog.
- **Auto save leaves the document alone** that the focus leaves for this dialog, as for the update's. Windows sometimes gave
  the focus back only once wxWidgets deleted the dialog, and the document was saved meanwhile, so the window gives it back itself.
- The test of a click on a box (Task 4) didn't always wait for the click, and failed once in the whole run; it waits for the
  button's release now.
- The installer's last page itself has never been seen nor heard: its entry is compiled, and its flags are compared by a test.

### Task 6: Update documentation

#### Steps
- [x] README and `CHANGELOG.md`; `installer/README.md`
- [x] `docs/architecture/associations.md`, new and listed in CLAUDE.md: the five states, Task 1's results, what is registered and
  taken away, what tests must never touch; `releasing.md` and `files-and-session.md` point to it
- [x] ticked in `docs/plans/000-master-plan.md`; the manual in `008-release.md`
- [x] validation commands pass (`Test-Installer.ps1` wasn't run: it really installs, and waits for the user's agreement)

## Post-completion

- **By the user, with JAWS and NVDA**: the page, with a kind partly checked; the installer's last page; the way to Windows' settings
  and back; one type with no program, and one that Notepad opens.
- **With a real installation**, once the user agrees: `./installer/Test-Installer.ps1`, whose checks of the associations and of
  the silent installation have never run; the last page with each box checked, and with both; the same with Stilion open, with
  and without a dialog.
- A look at Windows 10, which the installer accepts: until then, the button opens the general Default Apps page there.
