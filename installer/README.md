# The installer

`Build-Installer.ps1` builds Stilion's installer, and `Test-Installer.ps1` tests it by installing it. Nothing is
distributed before version 1.

## What you need

- What the main [README](../README.md) lists for building and publishing Stilion, PowerShell 7 included.
- [Inno Setup 6](https://jrsoftware.org/isinfo.php), 6.5 or later:
  `winget install --id JRSoftware.InnoSetup --exact`.
- To sign, which is optional: the Windows SDK's signing tools, the Artifact Signing client tools
  (`winget install --id Microsoft.Azure.ArtifactSigningClientTools --exact`), and `signing.json`, copied from
  `signing.example.json`. The credentials come from the environment (`AZURE_TENANT_ID`, `AZURE_CLIENT_ID`,
  `AZURE_CLIENT_CERTIFICATE_PATH`), or else from `az login`.
- To make the appcast that offers an installer to installed copies: NetSparkle's generator,
  `dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator`, and Stilion's update key in `keys`. The
  key is restored from its backup, never made again (`docs/architecture/releasing.md`).
- To upload both: `deploy.json`, copied from `deploy.example.json`, with the server's name in your SSH configuration
  and the folder there.

`signing.json`, `deploy.json` and the `keys` folder, which updates are signed with, stay on the maintainer's
machine: git ignores them.

## Building

```
./installer/Build-Installer.ps1
```

This gets the ripgrep that ships with Stilion (`scripts/Get-Ripgrep.ps1`, which downloads it only when it isn't there
already), publishes `stilion.exe`, runs its smoke check on a hidden desktop, and compiles `stilion.iss` into
`installer/Output/stilion-v<version>-setup.exe`. The version comes from GitVersion. With uncommitted changes it
stops, unless you add `-AllowDirty` for a trial build. `-NoPublish` takes the `stilion.exe` already in
`artifacts/publish`. When there is a `signing.json`, `stilion.exe`, the installer and the uninstaller are signed;
`-NoSign` leaves them unsigned.

`-Appcast` also writes `appcast.xml` and `appcast.xml.signature` beside the installer, signed with the update key,
with the release notes from `changelogs` in every interface language. `-NotesPath` and `-KeyPath` name other folders,
for a trial. It stops when a language has no notes, when the key isn't the one Stilion knows, and when the installer
isn't signed and you didn't add `-NoSign`. `-Deploy` does the same, then uploads everything; nothing is uploaded
before version 1. The steps of a release are in `docs/architecture/releasing.md`.

## What it installs

- For every user, into `Program Files\Oire\Stilion`, or for you alone, into
  `%LOCALAPPDATA%\Programs\Oire\Stilion`: Setup asks first.
- `stilion.exe`, `rg.exe` (ripgrep, which Stilion searches files with), the `stilion` command in `bin`, the license and
  the third-party notices.
- A shortcut in the Start menu, which Windows also needs to show Stilion's notifications.
- Stilion in Open with, as "Stilion Code Editor", for text and code files. Files still open in the programs they did
  before.
- The kinds of files you can have Stilion open, such as "C# source file", so that Windows knows their names. No extension
  has Stilion registered for it, so nothing changes until you choose it.
- The `stilion` command on `PATH`, unless you uncheck it, and "Open with Stilion" in File Explorer's menu, if you
  check it.

The last page offers to launch Stilion, and, unchecked, to "Choose which files Stilion opens", which opens Stilion's
Settings on File Associations. Both run as you, not as administrator. A silent installation or an update shows neither.

The uninstaller also takes away what Stilion registered for the types of files you had it open, from Stilion's own list
in the registry, `HKEY_CURRENT_USER\Software\Oire\Stilion\Capabilities`. Other programs' registrations stay, and so do
Stilion's when another installation of Stilion still opens the files. It does so for the account it runs as: when Windows
asked for another account's password to uninstall, or other people on the computer chose files for Stilion too, their
registrations stay. They do nothing, since Windows ignores a program that isn't there; installing Stilion again brings
them back. What you chose in Windows itself stays too, since only Windows changes it.

The uninstaller asks whether to remove your settings too, with everything Stilion keeps for you, such as a ripgrep it
downloaded, and keeps them unless you say Yes.

For a silent install, use Inno Setup's options: `/VERYSILENT /SUPPRESSMSGBOXES`, `/ALLUSERS` or `/CURRENTUSER`,
`/MERGETASKS="path,explorermenu"`. A silent uninstall (`unins000.exe /VERYSILENT /SUPPRESSMSGBOXES`) keeps the
settings; add `/REMOVESETTINGS` to remove them.

When Stilion updates itself, it starts its new installer with `/SILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE`, and
`/ALLUSERS` or `/CURRENTUSER` as it's installed now, and `/LOG=` with a file in Stilion's logs folder. With `/UPDATE`, the installer waits until Stilion has closed, and
opens it again at the end, updated or not (`docs/architecture/updates.md`).

## Testing

`Test-Installer.ps1` **really installs Stilion on your computer**, several times, and uninstalls it again. It takes
about a minute. Run it when you can spare that, and don't install other programs meanwhile:

```
./installer/Test-Installer.ps1
```

Start it from an ordinary PowerShell: it doesn't run as administrator, nor when Stilion is installed, running or
still registered for files of yours.
While it runs:

- Your own `PATH`, and then the one for every user, get a folder at their end for a few seconds each.
- The Start menu has a Stilion shortcut, File Explorer's menu has "Open with Stilion", Open with has Stilion Code Editor,
  Windows knows Stilion's kinds of files, and its list of installed apps has Stilion.
- Stilion is registered for two types of files made up for the test, `.stilion-installer-test` and
  `.stilion-installer-test-shared`.
- Windows may ask for administrator rights, twice or more, for PowerShell.
- A folder, `Program Files\Stilion.InstallerTest`, holds the copy installed for every user. The test doesn't start when
  that folder is there already.
- A registry key, `HKEY_CURRENT_USER\Software\Oire\Stilion.InstallerTest`, and a folder of the same name in each of
  your two `AppData\...\Oire` folders exist for the test alone.

Before it changes anything, it copies both `PATH`s, your Stilion settings and what Windows itself keeps once you have
picked Stilion in Open with into a folder under `%TEMP%`. At the end, or as soon as something fails, it uninstalls what
it installed, compares everything with those copies and puts back what differs. If the run is cut short, by a power cut
for example, put everything back with `./installer/Test-Installer.ps1 -Restore <folder>`; the run says the folder's name
as it starts.

What is installed for every user is there, and not under `%TEMP%` with the rest, because its uninstaller runs as
administrator: from a folder of yours, any program you run could put another file in its place first, and get those
rights. For the same reason, the installer is copied there and its hash compared, and the other steps that need
administrator rights are in a file run only with the right hash (`tests/TestSteps.ps1`). That part needs a PowerShell
that is itself in `Program Files`, as its installers and the Microsoft Store put it.

`-Part PathCode` tests only the code that edits `PATH`, on that registry key, and installs nothing. `-CheckOnly`
says whether the test could run. `-Verbose` lists each check.

## The files

- `stilion.iss`: the installer. `PathEntry.iss` is its code that edits `PATH`.
- `Languages/Custom.<language>.isl`: Stilion's own texts, one file for each interface language, following
  [the glossaries](../docs/glossaries). They have a byte order mark, which Inno Setup needs to read them.
- `Release.psm1`: what a release needs besides the installer: the checks of the key and of the upload's
  configuration, and the appcast. `AppcastNotes.psm1` puts the release notes in it and signs it.
- `bin`: the `stilion` command, for cmd.exe and PowerShell, and for Git Bash.
- `tests`: what `Test-Installer.ps1` compiles, and `TestSteps.ps1`, the steps it also runs as administrator.
