# Releasing

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

Installers and releases are built by hand on the maintainer's machine. CI never builds one to distribute: it has
no key. `installer/README.md` says what the installer needs, what it does and how to test it; `updates.md`, beside
this file, what installed copies do with a release.

## Before version 1

Nothing is distributed: no tag, no GitHub release, no upload. An installer for daily use is
`./installer/Build-Installer.ps1`, **from `master` only** (the user's decision, 2026-12-23), from a clean working tree,
and its version is 1.0.0.N, N counting the commits.

**There is never a `v1.0.0` tag.** `next-version` in `GitVersion.yml` stands in for the tag that would open the first
cycle. The tag would start N again from 0, and the copies installed before it would take every later build for an
older one, and never update. The first tag is version 1's own, with four parts.

**An installer built on a branch has a higher number than `master` will have after the merge.** Pull requests are
squashed: a branch of 23 commits becomes one, and N goes back. The copy that installer made takes `master`'s builds for
older ones, and says that it's up to date, until `master` has more commits than the branch had. Until then it's updated
by hand, with a build of `master`. Before version 1 is released, check that its N is above that of every build installed
anywhere.

## What the installer puts where

`[Files]` in `installer/stilion.iss` lists it, `Test-Installer.ps1` compares the installed folder with a list of its
own, and `installer/README.md` tells users. A file added goes into all three.

- For every user, into `Program Files\Oire\Stilion`; for one, into `%LOCALAPPDATA%\Programs\Oire\Stilion`.
- `stilion.exe`, `rg.exe`, `LICENSE` and `THIRD-PARTY-NOTICES.md`; `bin\stilion.cmd` and `bin\stilion`, whose folder
  goes on `PATH`. The .NET runtime and wxWidgets are inside `stilion.exe`.
- `rg.exe` is the ripgrep `src/Stilion/Tools/tools.json` pins: `Build-Installer.ps1` runs `Get-Ripgrep.ps1`, which checks
  its archive's SHA-256. Stilion's own signature isn't put on it. A newer version's license and dependencies are
  compared with `THIRD-PARTY-NOTICES.md`, which names the version.
- Later phases add, beside `stilion.exe`: `servers\` (Phase 4), `agent\` (Phase 5) and `manual\`
  (Phase 7). Plan 003's "Installed layout" has their folders.
- `Oire\Stilion.lnk` in the Start menu, with `App.AppUserModelId`, which Windows notifications need: its place is
  `App.ToastShortcutPath`. "Open with Stilion" in File Explorer's menu is in the registry.
- Windows' list of installed apps names it with its version, "Stilion 1.0.0.250". Nothing looks Stilion up by that name:
  its key there is `AppId`.
- Stilion is in Open with, as "Stilion Code Editor", for the extensions of `OpenWithTypes` in `installer/stilion.iss`:
  `Software\Classes\Applications\stilion.exe` holds all of it, its name, its icon, its command and `SupportedTypes`. The
  installer changes no default program and no extension's own key, which other programs share. The name is the exe's
  description too (`AssemblyTitle` in `src/Stilion/Stilion.csproj`); everywhere else Stilion is called Stilion.
- Each kind of file the user can have Stilion open has a ProgID, `Software\Classes\Oire.Stilion.<kind>`, with the type's
  name in the installer's language (`FileType...` in `installer/Languages`), its icon and its command; one more is for the
  extensions the user types. The list is `FileKinds` in `installer/stilion.iss`, `FileKindCatalog` in the app and
  `$kindKeys` in `installer/tests/TestSteps.ps1`, and tests compare the three. **The installer registers nothing for an
  extension**, neither in `OpenWithProgids` nor in `Capabilities`: either makes Windows ask about files that opened without
  a question before. A ProgID never changes its name, since what the user chose refers to it.
- What the user had Stilion open is registered by Stilion, not by the installer, and always under `HKEY_CURRENT_USER`
  (`WindowsAssociationRegistry`). The uninstaller takes it away by Stilion's own list there, `App.CapabilitiesKey`
  (`RemoveAssociations` in `installer/stilion.iss`): the values, never a key with anything left in it, and nothing another
  installation of Stilion still opens. It reaches only the account it runs as. **Neither the code nor a script ever makes a
  registry key again that is there**, as PowerShell's `New-Item -Force` does: other programs' entries would be gone.
- **Stilion never writes beside `stilion.exe`**, where a user has no right to. What it downloads goes under
  `%LOCALAPPDATA%\Oire\Stilion`, and the installer replaces only what it installed.
- The uninstaller asks whether the settings go too: the `Oire\Stilion` folder in `%APPDATA%` and in
  `%LOCALAPPDATA%`, with everything in them. It keeps them by default.

## The update key

- One Ed25519 pair signs the appcast and every installer in it: `keys/NetSparkle_Ed25519.priv` and `.pub`, made once,
  on 2026-12-23, with `netsparkle-generate-appcast --generate-keys --key-path keys`. The public half is
  `App.UpdatePublicKey`.
- **The private half is never made again, nor replaced.** Installed copies take only what it signs, so losing it
  leaves all of them without updates for ever. It is backed up off the machine. On another machine, put the backup
  into `keys/`.
- It is never committed, sent, shown or copied anywhere else, CI included. Git ignores `keys/`, whose files only the
  maintainer's account may read: restored on another machine, set that again.
- `Build-Installer.ps1` refuses a key that isn't `App.UpdatePublicKey`, one whose halves don't match, and NetSparkle's
  environment variables, which would take its place.
- This is not the Authenticode signature, which Windows reads and `installer/signing.json` sets up. The appcast is made
  after it, since it changes the installer's bytes.

## The release notes

The update dialog shows them, in the interface language. They are Markdown: `changelogs/<X.Y.Z>.md` in English, and
`changelogs/<X.Y.Z>/<language>.md` for each catalog in `src/Stilion/po`. A file and a folder named after the whole
version, `<X.Y.Z.N>`, come first when there is such a file. A build with `-Appcast` stops when one is missing or
empty, before anything is signed.

NetSparkle's generator puts the English notes in the item's `<description>`. `installer/AppcastNotes.psm1` adds each
translation as `<oire:notes xml:lang="de">` and signs the appcast again. The generator exits with 0 even when it
failed or found a wrong signature, so the scripts read what it says and check the appcast it wrote.

`CHANGELOG.md` is for users too, and holds everything that changed. Each phase adds to its `[Unreleased]` section, in
plain sentences.

## A release, step by step

First used for version 1 (`docs/plans/008-release.md`).

1. On `master`, with every change merged: bring the catalogs up to date (every string translated, none fuzzy), write
   the release notes and their translations, and move `CHANGELOG.md`'s `[Unreleased]` entries under the version. Commit, so
   the tree is clean.
2. `./installer/Build-Installer.ps1 -Appcast` signs `stilion.exe`, the installer and its uninstaller, and writes the
   appcast and its signature to `installer/Output/`. Try that installer. Then run it with `-Deploy`, which builds
   everything again and uploads the installer, the appcast's signature and the appcast, in that order, to the server in
   `installer/deploy.json`. It refuses a trial build. An unsigned installer needs `-NoSign`.
3. Tag that commit with the version it built as, four parts, and push the tag:
   `git tag -s v1.0.0.250 -m "Release 1.0.0.250"`, then `git push origin v1.0.0.250`. Add the version's link at the end
   of `CHANGELOG.md`.
4. Create the GitHub release from the tag, with the installer from `installer/Output/`:
   `gh release create v1.0.0.250 installer/Output/stilion-v1.0.0.250-setup.exe --title "Stilion 1.0.0.250" --notes-file changelogs/1.0.0.md`.
5. Open the next cycle on the next commit, never on the release's: a three-part tag, `v1.0.1` or `v1.1.0` after version
   1, "Start development of version 1.1.0".

## Trying an update

Installed copies ask `App.AppcastUrl` alone, over HTTPS, and there is no option for another address. A trial builds two
installers in another working tree of the repository, with `App.AppcastUrl` and `UpdateSource.IsAllowed` changed
for a server on this computer. The change is never committed, and those installers are never given to anyone.
`-AllowDirty -NoSign -Appcast -NotesPath <folder> -KeyPath <this repository's keys>` builds the newer one. A trial for
every user installs under `Program Files`, as `Test-Installer.ps1` does, never under the temporary folder: its
installers and uninstaller run as administrator (`installer/README.md`).
