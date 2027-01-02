# File associations

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of these files.

Settings, File Associations has the user choose the files Stilion opens, and the installer's last page offers to open it
(`--file-associations`). `AssociationService` says what Windows opens a type with and registers Stilion for it, through
`IAssociationRegistry`. The kinds of files are in `FileKindCatalog`, and their ProgIDs in the installer
(`releasing.md`).

## What Windows does

Tried on Windows 11, build 26300, on 2027-01-01, with made-up types and programs (`docs/plans/010-file-associations.md`,
or its copy in `completed/`, has each case). Microsoft documents little of it.

- **One program registered** in a type's `OpenWithProgids` opens it, with no default.
- **A second one registered** makes Windows ask at the next such file, even when the first was the default and had
  opened the files before. The default value of the type's key then counts for nothing, so Stilion never writes it.
- **`Capabilities` listed in `RegisteredApplications`** make Windows ask too, with nothing else registered, though
  `QueryCurrentDefault` still answers the earlier program. So the installer registers nothing for any type.
- **`Applications\stilion.exe` with `SupportedTypes`**, which puts Stilion in Open with, changes nothing.
- **Nothing but the user sets a default**: there is no API for it since Windows 8. What they chose is in
  `UserChoiceLatest`, or in the older `UserChoice`, under `Explorer\FileExts`; where the two differ, the newer one
  holds. Stilion only reads them, and never works around them. Windows writes some of them itself, so no sentence says that
  the user chose: "Windows is set to open .txt files in Notepad".
- **`QueryCurrentDefault` doesn't say whether Windows will ask**, so the programs registered are read too. Among those, a
  ProgID that doesn't exist is ignored, by Windows and by Stilion. In the user's choice it isn't: Stilion takes the type for
  another program's, without a name.
- **Stilion's own page in Windows' settings** opens only once Stilion has `Capabilities`, lists only the types in them, and
  is only on Windows 11. So the button opens Default apps itself before that, and after the page refused to change a type
  that isn't in Stilion's list. Windows 10 hasn't been tried.
- **How often Windows asks** isn't known, so nothing says that it asks once.

## The five states

For each type (`AssociationState`), and what checking its box does:

- `NoProgram`: Stilion is registered, and opens it from then on.
- `StilionAlone`: Stilion opens it, the only one registered. Unchecking takes that away.
- `OtherProgram`: another program is registered and the user chose none. Stilion is registered, and Windows asks at the
  next such file. A sentence under the tree says so, there from the start, never an item. It's announced once for each
  dialog: as a box is checked, or, for a type typed in the field, with what Apply says, and after OK once the dialog is gone.
- `ChosenStilion`: the user chose it in Windows, which alone can change that. `Applications\stilion.exe` counts as
  Stilion.
- `ChosenOther`: the user chose another program, or Windows did. Nothing is registered, and the page says that only
  Windows can change it. When a kind has such types and others Windows will ask about, both sentences are shown.

A type is checked when Stilion is registered for it or opens it, so also while Windows has still to ask, but not when
the user chose another program. The state is Windows', read each time; the settings file has none of it. Only the types
the user changed are applied.

## What is registered, and taken away

- **Always under `HKEY_CURRENT_USER`**, also when Stilion is installed for everyone: the kind's ProgID in the type's
  `OpenWithProgids`, the type in Stilion's own list (`App.CapabilitiesKey`), and that list in `RegisteredApplications`.
- **The list goes first and is cleaned last**, so a type registered is always in it. The page reads the types the user
  typed from it, and the uninstaller what to take away (`RemoveAssociations` in `installer/stilion.iss`), types a later
  version drops included.
- **Other programs' entries are in the same keys.** Only Stilion's values are deleted, and a key only once it's empty. A
  key that is there is never made again, as PowerShell's `New-Item -Force` does: everything in it would be gone.
- **The uninstaller** leaves what another installation of Stilion still opens, and reaches only the account it runs as.
- **Only the installed copy changes anything** (`InstalledCopy`): the ProgIDs start that one. A build from the source
  shows the page with its tree disabled.

## The tree

The boxes are Windows' own (`TVS_EX_PARTIALCHECKBOXES`), which screen readers know; JAWS didn't say pictures as they
changed. Left alone, Windows goes through the part state at each Space and click, so `AssociationTree` handles both. Windows
makes the pictures of the boxes for each tree and never frees them, nor does wxWidgets, so the tree does as it goes.
JAWS says the state twice as the user moves, by its own scripts.

## Tests

- **Never the user's associations.** Every test that makes a Settings dialog gives it a service over
  `FakeAssociationRegistry`; `MainWindowBuilder` does so by itself. No test opens Windows' settings
  (`AssociationsSettingsPage.OpenAddress`).
- **`WindowsAssociationRegistryTests`** write in a key of their own that stands for both roots. What must be asked of
  Windows itself has a type and programs made up for the test, deleted at the end, with what Windows notes about the
  type in `FileExts` and `ApplicationAssociationToasts`. The smoke check, which runs on users' computers too, asks about a
  type made up for it, registers nothing and deletes the key Windows makes in `FileExts`.
- **The uninstaller's part** is checked by `Test-Installer.ps1` alone, which really installs (`testing.md`).
