# File associations

## Overview

Stilion's installer registers it in "Open with", but nobody can make Stilion open their code files without finding their
way through Windows' settings. This adds a File Associations page to Stilion's Settings, where the user chooses kinds of
files, and an offer at the end of the installation that opens this page.

It comes after Phase 3 (`004-navigation-and-search.md`) and before large files in parts (`009-large-files.md`), as a pull
request of its own.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding.

## Done when

- [ ] Settings has a File Associations page that shows, for each kind of file, whether Stilion opens it now, and changes it
- [ ] a kind of file with no program chosen opens in Stilion once its box is checked and the dialog applied; one with
  another program chosen is named, and Windows' own page for Stilion opens to change it
- [ ] unchecking a box gives a type back, and leaves nothing of Stilion's as its default
- [ ] the installer's last page offers "Choose which files Stilion opens", which opens that page; a silent installation and an
  update never do, and change no association
- [ ] uninstalling leaves no association that leads to a missing program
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
  `testing.md`, `files-and-session.md` (the command line and the single instance), `releasing.md` (the installer).

### What there is

- `installer/stilion.iss`: `[Registry]` with "Open with Stilion" for File Explorer's menu (a task, off by default) and, from
  Phase 3's last commits, Stilion's entry in Open with. `HKA` writes for everyone or for one user, as it's installed.
- `src/Stilion/Ui/Dialogs/SettingsDialog.cs` and `Ui/SettingsPages/`: a page derives from `SettingsPanel`; `FilesSettingsPage`
  is an example. OK and Apply go through `Apply`.
- `src/Stilion/StartupOptions.cs`, `Utils/Constants/CommandLine.cs`, `Services/CommandLineRouter.cs`: options, and handing them
  to a running copy.
- `GrammarCatalog`: the languages Stilion colors, with their extensions.
- `installer/Test-Installer.ps1`: installs for one user and for everyone, and compares what's left.

### What Windows allows

From Microsoft's documentation, read on 2026-12-30:

- A program can't take a type the user already chose a program for: "The choice of default should be user driven." Since Windows
  8, only `IApplicationAssociationRegistration::QueryCurrentDefault` works of that interface.
- `ms-settings:defaultapps?registeredAppMachine=<name>` (installed for everyone) and `registeredAppUser=<name>` (for one user)
  open Stilion's own page in Windows' Settings, from Windows 11 21H2 and 22H2 with the updates of April 2023. The name is
  Stilion's value in `Software\RegisteredApplications`. For older versions the documentation says nothing.
- That page needs `Capabilities` with `ApplicationDescription`, `FileAssociations`, and ProgIDs of Stilion's own.
- The default value of `Software\Classes\.<extension>` counts only if its ProgID is registered; otherwise Windows ignores it.
- After a change, `SHChangeNotify` with `SHCNE_ASSOCCHANGED`.
- **Not documented**: whether that default value, written for the user, makes Stilion the default on Windows 10 and 11 where
  the user has chosen nothing. Task 1 finds out.

### Decisions already made (do not revisit)

The user's, of 2026-12-30:

- Stilion offers associations after the installation, as 7-Zip and WinRAR do, and in Settings.
- It comes before large files in parts.

This plan's:

- **One list, in Stilion**, which the installer opens. The installer has no list of its own to keep the same and to
  translate, and Stilion's page is tested with screen readers.
- **Kinds of files, not single extensions**: ordinary check boxes, some ten of them, such as "C# (.cs, .csx, .csproj)". They
  read well everywhere, where a list with check boxes would first have to prove it. A box is in its third state when
  Stilion opens some of its types.
- **The state is Windows'**, asked each time the page is made; Stilion's settings file keeps none of it.
- **Stilion never works around the user's choice in Windows**: it doesn't write `UserChoice`, and doesn't try to compute its
  hash. For such types it opens Windows' page.
- **Not offered as a kind**: what runs on a double click (`.bat`, `.cmd`, `.reg`, `.vbs`, `.wsf`), and what everyone opens in a
  browser or a viewer (`.html`, `.svg`). They stay in Open with.
- **Associations are the user's**, written under `HKEY_CURRENT_USER`, also when Stilion is installed for everyone. The ProgIDs
  and the capabilities are the installer's.
- **Nothing is preselected.** Opening the page or installing changes nothing until the user checks a box.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests, success and error paths; interface changes add `AccessibilityInfo` checks and captured
  announcements.
- **Tests never touch the user's associations**: the registry comes through an interface, and the tests that need the real one
  use extensions and ProgIDs made up for them, removed at the end.
- A task that adds or changes a string translates it in every catalog, and in the installer's six languages, in the same task.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Find out what Windows really does

#### Files
- Modify: this plan

#### Steps
- [ ] with a made-up extension and ProgID, under `HKEY_CURRENT_USER`: does the default value alone make `QueryCurrentDefault`
  and `ShellExecute` answer with it, and does Windows ask the user the first time? Then the same with another program in
  `OpenWithProgids`. No window opens on the user's desktop without their agreement
- [ ] what `QueryCurrentDefault` answers for a type with a choice of the user's, with none, and unknown
- [ ] what the `ms-settings` addresses do on this version of Windows, once the user has agreed to see the page
- [ ] write the results here; if the default value doesn't suffice, the page sends the user to Windows for every type, and
  Tasks 3 and 4 change accordingly. Everything made for the trial is removed
- [ ] no code changes in this task

### Task 2: Register Stilion's types in the installer

#### Files
- Create: `src/Stilion/Services/Associations/FileKind.cs`, `FileKindCatalog.cs`
- Modify: `installer/stilion.iss`, `installer/Test-Installer.ps1`, `installer/README.md`
- Create: `tests/Stilion.Tests/Services/Associations/FileKindCatalogTests.cs`

#### Steps
- [ ] `FileKindCatalog`: the kinds, with their translated names and extensions, from the languages Stilion colors
- [ ] the installer registers a ProgID for each kind, with its icon and its "open" command, `Capabilities` with every extension,
  `RegisteredApplications`, and `OpenWithProgids`; all removed by the uninstaller
- [ ] a test compares the installer's extensions with the catalog, as `InstallerScriptTests` compares the shortcut
- [ ] tests: no extension twice, none of those the Decisions leave out; the installer's test checks the keys, installed for one
  user and for everyone, and after uninstalling
- [ ] validation commands pass

### Task 3: Read and change associations

#### Files
- Create: `src/Stilion/Services/Associations/AssociationService.cs`, `IAssociationRegistry.cs`, `WindowsAssociationRegistry.cs`,
  `AssociationState.cs`
- Create: `tests/Stilion.Tests/Services/Associations/AssociationServiceTests.cs`, `WindowsAssociationRegistryTests.cs`

#### Steps
- [ ] for each extension: Stilion opens it, nothing does, or another program does, whose name is given
- [ ] associate and give back, as Task 1 settled; giving back removes only what is Stilion's, and brings back the ProgID that was
  there before, if there was one
- [ ] the shell is told once after all changes; a refused write is logged and reported for its types, and the others go on
- [ ] whether Stilion is installed, for everyone or one user; a copy that isn't, such as a build, says so and changes nothing
- [ ] tests: each state, changes both ways, a type changed by another program meanwhile, access denied, not installed
- [ ] validation commands pass

### Task 4: The File Associations page

#### Files
- Create: `src/Stilion/Ui/SettingsPages/AssociationsSettingsPage.cs` and its tests
- Modify: `src/Stilion/Ui/Dialogs/SettingsDialog.cs`

#### Steps
- [ ] a check box for each kind with its extensions, in its third state for some of them; Select All and Select None; each with
  a letter of its own in every language
- [ ] OK and Apply change what can be changed. If other types have a program the user chose, one dialog names them and asks to
  open Windows' settings: "Another program opens .txt and .log. Only Windows' settings can change that. Open them?"
- [ ] a button, "Windows' Default Apps", that opens Stilion's page there, or the general one where Windows has none
- [ ] coming back from Windows' settings, the boxes show the new state, silently
- [ ] not installed: the boxes are disabled, and a line above them says why
- [ ] tests: MSAA names, roles and states, the third one included; what's applied; the dialog's words and choices; no
  announcement as the state is read again
- [ ] validation commands pass

### Task 5: The offer at the end of the installation

#### Files
- Modify: `src/Stilion/StartupOptions.cs`, `src/Stilion/Utils/Constants/CommandLine.cs`,
  `src/Stilion/Services/CommandLineRouter.cs`, `installer/stilion.iss`, `installer/Languages/*.isl`,
  `installer/Test-Installer.ps1`, and their tests

#### Steps
- [ ] `--file-associations` opens Settings on that page, in the running copy if there is one
- [ ] the installer's last page has "Choose which files Stilion opens", unchecked, beside "Launch Stilion"; both checked open one
  window. It runs as the user who installs, not as administrator, and not after a silent installation or an update
- [ ] uninstalling removes the current user's defaults that name Stilion; another user's lead to an unregistered ProgID, which
  Windows ignores
- [ ] tests: the option alone, with files, and handed over; the installer's test for what's left after uninstalling
- [ ] validation commands pass

### Task 6: Update documentation

#### Steps
- [ ] README and `CHANGELOG.md`; `installer/README.md`
- [ ] `docs/architecture/releasing.md` (what the installer registers) and `files-and-session.md` (the option), or a file of its
  own if it grows; CLAUDE.md's list, if so
- [ ] ticked in `docs/plans/000-master-plan.md`; the manual in `008-release.md`
- [ ] validation commands pass

## Post-completion

- **By the user, with JAWS and NVDA**: the page and its third state; the installer's last page; the way to Windows' settings
  and back; one type with no program, and one that Notepad opens.
- A look at Windows 10, where Stilion's own page in Windows' settings may not exist.
