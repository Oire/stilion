# Phase 2: first release

## Overview

Phase 1 made Punctum an editor the maintainer wants to use every day. This phase makes it installable
and keeps it up to date, so daily use starts now rather than at the end of v1 (the user's decision,
2026-12-20). It covers a trademark search for the name, the repository made ready to go public, the
bottom pane with a Notifications page, the interface in French, German, Russian, Ukrainian and Hebrew
(Hebrew right to left), the `punctum` and `punc` commands, an Inno Setup installer (as Ondine's),
updates through NetSparkle, and releases built by hand on the maintainer's machine, as Ondine's and
SIC!'s are. Releases from here to v1 are previews.

The release work used to be the last phase. It was split on 2026-12-20: this phase takes what makes
Punctum installable and updatable, and Phase 7 (`008-release.md`) keeps the user manual, the release
checklist and closing v1. The phases between add their own parts to the installer: ripgrep (Phase 3),
the language servers (Phase 4) and the Linux agents (Phase 5).

See `docs/plans/000-master-plan.md` for the binding decisions.

**Written after Phase 1 landed**, from the release plan written on 2026-12-12. It relies on what Phase
1 built: the published `punctum.exe` (`./scripts/Test-Publish.ps1`), `StartupOptions` and
`CommandLineRouter`, `SettingsService` and the settings dialog, `InterfaceLanguages`,
`SessionService` (hot exit), `CommandCatalog`, `MainWindow`, `PaneNavigator`, `SideBarSplitter`.
Before Task 1, check each against the code and update this plan where they differ (mark the changes
with "➕").

## Done when

- [ ] the name Punctum has passed a trademark search, recorded, or the user has chosen what to do about
  a conflict
- [ ] committed files name no private repository, private tool or local path, or the user has chosen
  how the plans are handled; the repository can go public whenever the user decides
- [ ] the bottom pane exists (View, Panel), with a Notifications page (View, Notifications, Ctrl+K N)
  whose notifications carry their own actions; a new notification is announced once and never moves the
  focus
- [ ] the interface is translated into French, German, Russian, Ukrainian and Hebrew, chosen in Settings,
  with no fuzzy or empty entries and unique mnemonics; in Hebrew the window is laid out right to left
  while the editor stays left to right
- [ ] the installer installs Punctum for all users into Program Files by default (or for the current user
  alone, if they choose), puts a `bin` folder on `PATH` with `punctum.cmd`, `punc.cmd` and extensionless
  `punctum` and `punc` shell scripts for Git Bash, and uninstalls cleanly
- [ ] Help, Check for Updates and a daily check (a setting) find, verify and install a new version
  through NetSparkle, saving the session first (hot exit); a background check that finds one posts a
  notification
- [ ] `./installer/Build-Installer.ps1 -Appcast` builds a signed installer and an appcast signed with
  Punctum's own Ed25519 key, whose private half stays in the gitignored `keys/` on the maintainer's
  machine; the first preview is released by hand, tagged with its four-part version, with its GitHub
  release
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Punctum.slnx`
- test: `dotnet test --project tests/Punctum.Tests`
- Engine tests: `dotnet test --project tests/Punctum.Engine.Tests`
- format check: `dotnet format Punctum.slnx --verify-no-changes`
- catalogs (from Task 6): `./src/Punctum/locale/scripts/Check-Catalogs.ps1`, or WxKit's own check if
  Task 6 picks its layout
- publish and smoke run: `./scripts/Test-Publish.ps1`
- installer (from Task 9): `./installer/Build-Installer.ps1 -AllowDirty` for a trial build, then its
  silent install, smoke run and uninstall check (`./installer/Test-Installer.ps1`)

## Context

### Read first

- `CLAUDE.md` (Versioning: three-part tags open a cycle, the release commit gets a four-part tag;
  Localization; Dependencies).
- Ondine's release tooling, the model for this phase: `installer/ondine.iss`, `installer/Build-Installer.ps1`
  (publish, Inno Setup, Authenticode signing through Azure Artifact Signing when `installer/signing.json`
  exists, a NetSparkle Ed25519-signed appcast with the key in the gitignored `keys\`, `-Deploy` to the
  download server from `installer/deploy.json`), `installer/Languages/`, `installer/CodeDependencies.iss`;
  its `Services/UpdateService.cs` and the types beside it (NetSparkle 3.1.0 driven by Ondine's own UI).
- Ondine's localization, the model for Tasks 6 and 7: its CLAUDE.md's "Localization" section (catalogs at
  `src/Ondine/locale/<code>/Ondine.po` declared as `WxKitCatalog` items, `dotnet build -t:WxKitExtract`
  for the template, no fuzzy entries, WXKIT1001 to WXKIT1005 as errors, unique mnemonics checked by
  `MnemonicTests`, untranslated entries that wxWidgets' own catalog translates, fixed terms per language
  in `docs/glossaries/<code>.json`); `EngineText` (the `_` for code that doesn't reference WxKit, handed
  WxKit's lookup at startup); `Utils/InterfaceLanguage.Apply` (the catalogs, then
  `Application.LayoutDirection`, then the cultures, before any window is created); its CI's gettext step
  (`mlocati/gettext-iconv-windows`, checked against a SHA-256) and `locale/scripts/Check-Catalogs.ps1`;
  `tests/Ondine.Tests/Ui/MnemonicTests.cs`.
- NetSparkle (`github.com/NetSparkleUpdater/NetSparkle`, Oire keeps a fork): the UI-less core with a
  custom UI, Ed25519 signatures, `netsparkle-generate-appcast` (a global dotnet tool, which also
  generates the key pair with `--generate-keys`).
- Oire's organization-wide community files (`github.com/Oire/.github`: `SECURITY.md`,
  `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SUPPORT.md`), which GitHub shows for every Oire repository
  that has none of its own.

### Decisions already made (do not revisit)

- **Installer**: Inno Setup, as Ondine's. For all users by default, into `{autopf}\Oire\Punctum`
  (Program Files), with administrator rights (the user's decision, 2026-12-20); Inno Setup's
  privileges dialog (`PrivilegesRequiredOverridesAllowed=dialog`) lets the user install for the current
  user alone instead, into `%LOCALAPPDATA%\Programs\Oire\Punctum`. A per-machine install asks for
  administrator rights (UAC) for every update too, since the updater runs the installer. Contents in
  this phase: `punctum.exe`; `bin\` with `punctum.cmd`, `punc.cmd`, `punctum` and `punc`; `LICENSE` and
  `THIRD-PARTY-NOTICES.md`. Later phases add `rg.exe` (Phase 3); `servers\` with the bundled language
  servers and `servers\runtimes\` with their runtimes (Phase 4); `agent\linux-x64\`,
  `agent\linux-arm64\` and `agent\linux-musl-x64\`, each with `punctum-agent` and `rg` (Phase 5); and
  `manual\` (Phase 7). These are the paths those phases look for beside `punctum.exe` (see Technical
  details).
- **Punctum never writes beside `punctum.exe`.** Program Files isn't writable without administrator
  rights, so whatever the app downloads later (ripgrep, language servers; Phases 3 and 4) goes under
  `%LOCALAPPDATA%\Oire\Punctum\tools\`, per user, as the machine's own files do.
- **`PATH`**: the installer adds `bin` to the machine's `PATH` (or the user's, for a per-user install)
  and removes it on uninstall, as VS Code's installer does, with a task the user can untick.
- **Settings, logs, sessions and backups are the user's**: the uninstaller leaves `%APPDATA%\Oire\Punctum`
  and `%LOCALAPPDATA%\Oire\Punctum` alone unless the user ticks "Also remove my settings".
- **Updates**: NetSparkle with Ed25519-signed appcasts, its core driven by Punctum's own WxKit dialog
  (never NetSparkle's WinForms or WPF UI). Punctum has its own key pair, generated with
  `netsparkle-generate-appcast --generate-keys` in the release task, as Ondine's and SIC!'s were. The
  pair lives in the gitignored `keys/` on the maintainer's machine, its private half backed up off the
  machine by the user; it's never committed and never stored anywhere else, CI included (the user's
  practice). The public half in `App.UpdatePublicKey` never changes: installed copies accept only
  updates signed with it.
- **Releases are built by hand** on the maintainer's machine, as Ondine's are: CI never builds a release
  (it has no key). `Build-Installer.ps1 -Appcast` builds, signs and writes the appcast, `-Deploy`
  uploads it, and the tag and the GitHub release follow (Release, step by step).
- **Version numbers** come from GitVersion only; the release commit carries the four-part tag of the
  version it builds as (CLAUDE.md, "Versioning"). The repository has no tag yet, and `next-version:
  1.0.0` in `GitVersion.yml` stands in for the first cycle's tag, as in Ondine. The previews are 0.x
  only if the user wants them so: then `next-version` becomes the first preview's version (`0.1.0`
  suggested), since it's a floor below which tags don't count, and Phase 7 opens v1 with `v1.0.0`.
  Ask before Task 11.
- **Languages** (the user's decision, 2026-12-20): French, German, Russian, Ukrainian and Hebrew, at
  least. Claude translates them, following the terms of VS Code's own translations and other editors and
  codebases; the user reviews only where something clashes. From this phase on, every task that adds or
  changes a string the user sees updates every catalog in the same task, so no catalog falls behind.
- **Right to left**: in Hebrew, the window, its panes and dialogs are laid out right to left, as
  Ondine's are (`Application.LayoutDirection`); the editor, and fields that hold code, paths, globs or
  shortcuts, stay left to right.
- **Notifications**: a page of the bottom pane, as VS Code's notification center is, for what the user
  may act on later rather than at once: an update available, a missing tool to download, a stopped
  language server to restart, a lost connection to retry. Each notification is a short sentence with its
  own actions (buttons); posting one is announced once and changes the status bar's count, and never
  opens the pane or moves the focus. A question that needs an answer now (save changes, a file changed
  on disk while edited here) stays a dialog.
- **The repository's community files are Oire's**: no `SECURITY.md`, `CONTRIBUTING.md` or
  `CODE_OF_CONDUCT.md` of Punctum's own; GitHub shows the organization's from `github.com/Oire/.github`.
- **The agent and `punc` print English**: they're Linux console programs with no catalogs in v1.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths; interface
  changes add `AccessibilityInfo` checks and captured announcements.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Secrets (signing configuration, the Ed25519 private key, deploy credentials) live outside the
  repository, in gitignored files on the maintainer's machine (`installer/signing.json`,
  `installer/deploy.json`, `keys/`), with `.example` files committed beside the configuration, as
  Ondine does. None of them goes to CI.
- Follow CLAUDE.md throughout. When scope changes, update this plan: new tasks get a "➕" prefix,
  blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Check the plan against the code, and renumber the phases in code comments

#### Files
- Modify: this plan where Phase 1 named or built something differently; code comments that name a
  phase (`src/`, `tests/`, `scripts/`)

#### Steps
- [ ] Check every type and file this plan names against the code (see "Written after Phase 1 landed"),
  and mark what differs with "➕".
- [ ] The phases were renumbered on 2026-12-20 (this phase came in as Phase 2): every comment in the code
  that names Phase 2 to 6 meant the old numbers. Read each, and change it to the new number (search
  became Phase 3, language servers 4, agent and WSL 5, SSH 6, the release 7).
- [ ] validation commands pass

### Task 2: Search for trademarks on the name (gate)

#### Files
- Create: `docs/release/trademark-search.md`

#### Steps
- [ ] Search the public registers for "Punctum" and close variants in Nice classes 9 (software) and 42
  (software services): the USPTO's trademark search, EUIPO's eSearch plus and TMview, WIPO's Global
  Brand Database, and the UK IPO; and search for software products and companies already using the name
  (app stores, GitHub, package registries, the web).
- [ ] Record each search: where, when, the query, and every hit with its owner, classes, status and
  whether it could conflict, in plain words. This is a record for the user, not legal advice; say so at
  the top.
- [ ] If anything could conflict, mark this task ⚠️ and stop: keeping the name, asking a lawyer, or
  renaming is the user's decision (the master plan lists the names already dropped).
- [ ] validation commands pass (documentation only)

### Task 3: Get the repository ready to go public

#### Files
- Modify: `docs/plans/**`, `CLAUDE.md`, `README.md`, anything else the search finds

#### Steps
- [ ] Find every mention of private repositories, private tools and local paths in committed files (the
  Ondine references in `docs/plans` above all, which Phase 0's post-completion noted), and replace each
  with a public reference or a plain description ("Oire's own conventions"), or, if the user prefers,
  record in CLAUDE.md that `docs/plans` is exempt. Ask the user which before editing, and whether the
  history's older commits, which keep those mentions, are fine as they are.
- [ ] Check that GitHub shows Oire's organization-wide security policy, contributing guide and code of
  conduct for the repository; the README links to them rather than to files of its own.
- [ ] README: a first paragraph for strangers (what Punctum is, for whom, a short feature list), how to
  install, how to build, how to contribute, the license.
- [ ] validation commands pass

### Task 4: Add the bottom pane

#### Files
- Create: `src/Punctum/Ui/Panes/BottomPane.cs`
- Modify: `src/Punctum/Ui/MainWindow.cs`, `src/Punctum/Ui/PaneNavigator.cs`, `CommandCatalog.cs`,
  the session state (`src/Punctum/Services/Session/WindowState.cs`: its visibility and height)
- Create: `tests/Punctum.Tests/Ui/Panes/BottomPaneTests.cs`

#### Steps
- [ ] `BottomPane`: a `Notebook` in a splitter under the editor tabs, hidden by default, its pages added
  by their owners (Notifications in Task 5; Search in Phase 3; Problems and References in Phase 4). Its
  visibility, height and current page are kept in the session.
- [ ] `PaneNavigator`: F6 and Shift+F6 include the bottom pane while it's shown, landing on the current
  page's first control; Escape in it returns to the editor. View, Panel (Ctrl+J, as VS Code) toggles
  it; the sash has keyboard equivalents beside Phase 1's Wider and Narrower Side Bar (Ctrl+K Right
  and Ctrl+K Left): View, Taller Panel (Ctrl+K Up) and Shorter Panel (Ctrl+K Down), the user's choice,
  2026-12-20. The arrow says where the sash goes, as for the side bar: the panel's sash is at its top,
  so Up makes it taller. They're chords through `ChordHandler`, as Ctrl+K Left is (Ctrl+Alt with an
  arrow is refused).
- [ ] tests: hidden at first; F6 order with it shown; Escape; toggling it while it has the focus moves
  the focus to the editor; Ctrl+K Up and Ctrl+K Down change the height, each in its direction; the
  session keeps it
- [ ] validation commands pass

### Task 5: Add notifications

#### Files
- Create: `src/Punctum/Notifications/NotificationCenter.cs`, `Notification.cs`, `NotificationAction.cs`,
  `NotificationSeverity.cs`, `src/Punctum/Ui/Panes/NotificationsPane.cs`
- Modify: `src/Punctum/Ui/MainWindow.cs` (the page, the status bar's field), `src/Punctum/Ui/StatusBarField.cs`,
  `CommandCatalog.cs`, `src/Punctum/Documents/AutoSaver.cs` (its failure)
- Create: `tests/Punctum.Tests/Notifications/NotificationCenterTests.cs`, `tests/Punctum.Tests/Ui/Panes/NotificationsPaneTests.cs`

#### Steps
- [ ] `NotificationCenter`, one for the app: `Post(Notification)`, `Dismiss`, `Changed`. A `Notification`
  has a short sentence, a severity (information, warning, error), the time, its actions (each a label
  with a mnemonic and what it does) and, when it concerns one window (a language server, a connection),
  that window; it shows only there. A notification posted with the key of an earlier one replaces it
  ("Reconnecting to Ubuntu" by "Reconnected to Ubuntu"), so retries never pile up. Running an action may
  dismiss its notification, as the action says.
- [ ] Posting announces the sentence once through `IAnnouncer`, and changes the status bar's
  notifications field ("2 notifications", empty with none) silently; it never opens the pane nor moves
  the focus or the selection.
- [ ] `NotificationsPane`, a page of the bottom pane: a list labeled "Notifications" (also
  `SetAccessibleName`), newest first, each item its sentence and time; under it, a button for each of
  the selected notification's actions, then Dismiss and Clear All, each with a mnemonic. Enter in the
  list runs the first action, Delete dismisses, and the list's context menu (Shift+F10, the Applications
  key, a right click) holds the same commands. View, Notifications (Ctrl+K N, the user's choice,
  2026-12-20; a chord through `ChordHandler`, like Save All's Ctrl+K S) shows the bottom pane on this
  page with the newest notification selected.
- [ ] Auto save's failure (Phase 1: said once, on the status bar and through the announcer) also posts a
  notification, so it can be read again later; it's announced once, not twice.
- [ ] Notifications aren't kept in the session.
- [ ] tests: posting announces once and changes the count; replacing by key; a window's notification
  shows only in that window; the pane's MSAA names and roles in order; the buttons follow the selection;
  Enter runs the first action; Delete dismisses; Ctrl+K N shows the page with the newest selected;
  posting never moves the focus (the editor keeps it, and
  so does the list); auto save's failure announced once
- [ ] validation commands pass

### Task 6: Set up the translation catalogs

#### Files
- Create: the template and `Check-Catalogs.ps1`, where the chosen layout puts them (Ondine's:
  `src/Punctum/locale/Punctum.pot`, `src/Punctum/locale/scripts/Check-Catalogs.ps1`), and
  `src/Punctum.Engine/Utils/EngineText.cs` if the Engine has strings the user sees
- Modify: `src/Punctum/Punctum.csproj`, `.github/workflows/dotnet.yml` (the gettext step), `.gitignore`
  (`.mo` files), `src/Punctum/Utils/InterfaceLanguages.cs` (the layout direction)
- Create: `tests/Punctum.Tests/Localization/TranslationCatalogTests.cs`, `MnemonicTests.cs`

#### Steps
- [ ] WxKit 0.2.0-preview.5's own defaults differ from Ondine's layout: catalogs as `po/<language>.po`
  with no `WxKitCatalog` items, the template as `po/<domain>.pot` (`WxKitTranslationTemplate` moves
  it), `-t:WxKitUpdateCatalogs` to merge it into the catalogs, and a catalog check of its own
  (`WxKitCheckCatalogs`) at build time. CLAUDE.md already says `po/`. Pick one layout first, and keep
  CLAUDE.md, this plan and the validation commands in step with it.
- [ ] Extract the template as Ondine does (`dotnet build -t:WxKitExtract`), and check that every string
  the user sees is in it: search the code for string literals shown to the user outside `_()` (message
  boxes, labels, announcements, status bar text, dialog titles) and fix what's found. Engine strings the
  user sees, if any, go through an `EngineText._` of the Engine's own, as Ondine's `EngineText` does:
  the extractor finds it, `Program` hands it WxKit's lookup at startup, and it returns English until
  then and in tests.
- [ ] CI installs gettext as Ondine's workflow does (pinned release, SHA-256 checked) so the build
  compiles and embeds the catalogs with `msgfmt`; it fails if the committed template is out of date with
  the code. README's "What you need" gains msgfmt, as CLAUDE.md says.
- [ ] WXKIT1001 to WXKIT1005 (accelerators and shortcuts lost or added in a translation) stay errors,
  through `MSBuildTreatWarningsAsErrors`.
- [ ] `Check-Catalogs.ps1` (or WxKit's check): rejects fuzzy entries, which WxKit silently leaves out of
  the build, and empty translations in every catalog, as Ondine's does. `TranslationCatalogTests` checks
  each catalog loads and is complete; `MnemonicTests` checks mnemonics are unique per menu level and per
  window and tab in every language (every menu built from `CommandCatalog`, every dialog, the explorer's
  and the editor's context menus), wxWidgets' stock buttons and entries wxWidgets' own catalog
  translates included, as Ondine's does.
- [ ] `InterfaceLanguages.Apply` sets `Application.LayoutDirection` from the language, after the catalogs
  and before any window, as Ondine's `InterfaceLanguage.Apply` does; the editor (`EditorPage`'s text
  control) and the fields that hold code, paths, globs or shortcuts set left to right for themselves.
- [ ] The settings' interface language lists English and every catalog's language, each in its own name
  ("Українська", "Русский", "Français", "עברית"). Phase 1 built it (`InterfaceLanguages`, the General
  page, "System" first): check it lists the new catalogs, rather than build it.
- [ ] validation commands pass, including the catalog check

### Task 7: Translate the interface

#### Files
- Create: a catalog for each of `fr`, `de`, `ru`, `uk` and `he`, where Task 6's layout puts them;
  `docs/glossaries/<code>.json` for each, as Ondine's
- Create: `installer/Languages/` files come with Task 9

#### Steps
- [ ] Before translating, write each language's glossary (`docs/glossaries/<code>.json`): the fixed terms
  (editor, tab, pane, explorer, workspace, folder, search, match, notification, language server,
  completion, hot exit's wording, and the like), taken from VS Code's own translations
  (`github.com/microsoft/vscode-loc`), Notepad++'s and Ondine's catalogs, so Punctum says what users of
  other editors already know. The user reviews only where something clashes.
- [ ] For each, create the catalog from the template, translated in full, in short plain sentences as
  the English is; keep placeholders and shortcuts; give every menu and window unique mnemonics; follow
  the glossary.
- [ ] Hebrew: check that the window, the panes, the tabs and every dialog are mirrored, the editor stays
  left to right, and the caret and selection in the editor behave as in English.
- [ ] Start the app in each language and check by ear with JAWS or NVDA that menus, dialogs and
  announcements read naturally; record anything awkward and fix it. This is the user's check, for the
  languages they read; Claude checks the rest with NVDA's speech viewer or a recording backend.
- [ ] CLAUDE.md, "Localization": the catalogs, the glossaries, the right-to-left rule, and the rule that
  every task changing a string the user sees updates every catalog.
- [ ] tests: `TranslationCatalogTests` and `MnemonicTests` pass for every catalog; in Hebrew, the main
  window's layout direction is right to left and the editor's left to right
- [ ] validation commands pass, including the catalog check

### Task 8: Write the `bin` commands

#### Files
- Create: `installer/bin/punctum.cmd`, `installer/bin/punc.cmd`, `installer/bin/punctum`, `installer/bin/punc`
- Create: `tests/Punctum.Tests/Installer/BinCommandTests.cs`

#### Steps
- [ ] `punctum.cmd` and `punc.cmd`: start `..\punctum.exe` (relative to the script) with every argument
  passed through untouched (`%*`), without waiting (it's a GUI program), from the caller's current
  folder, so relative paths resolve there; the exit code is 0 once handed over. They are the
  repository's first batch files, which cmd.exe can misread with LF endings: add `*.cmd text eol=crlf`
  to `.gitattributes` and change its comment, which says there are none.
- [ ] `punctum` and `punc`: POSIX shell scripts for Git Bash and MSYS2 that do the same with `"$@"`,
  turning arguments that are MSYS paths (`/c/repo/x.cs`) into Windows paths with `cygpath -w` when
  `cygpath` exists, and leaving everything else alone. LF line endings (`.gitattributes`).
- [ ] tests: from a temporary folder, `punc.cmd file.cs:12` hands `punctum.exe` (a test stub executable
  that records its arguments and current folder) the right arguments and folder; arguments with spaces
  and `&`; the shell script under Git Bash when it's installed (skipped quickly when not)
- [ ] validation commands pass

### Task 9: Build the installer

#### Files
- Create: `installer/punctum.iss`, `installer/Build-Installer.ps1`, `installer/Test-Installer.ps1`,
  `installer/Languages/Custom.<code>.isl` (English and each Task 7 language), `installer/signing.example.json`,
  `installer/deploy.example.json`, `installer/README.md`
- Modify: `.gitignore` (`installer/signing.json`, `installer/deploy.json`, `keys/`, `installer/Output/`),
  `src/Punctum/StartupOptions.cs`, `src/Punctum/Utils/Constants/CommandLine.cs`

#### Steps
- [ ] `punctum.iss`, from Ondine's: the Decisions' install folder, privileges (all users by default, the
  privileges dialog for the current user alone) and this phase's contents; a Start menu shortcut; the
  `PATH` task (on by default, the machine's or the user's `PATH` to match the install); an optional "Add
  'Open with Punctum' to File Explorer's menu" task for files and folders (off by default), removed on
  uninstall; the "Also remove my settings" choice on uninstall; the installer's languages (English and
  Task 7's, Hebrew right to left); Inno Setup's own accessibility kept (no custom pages without labels).
  Keep it ready for components: Phase 4 adds the language servers as components.
- [ ] `Build-Installer.ps1`, from Ondine's: refuses a dirty tree unless `-AllowDirty`; publishes the app
  (`Test-Publish.ps1`); builds the installer with Inno Setup's `ISCC`; signs `punctum.exe`, the installer
  and the uninstaller when `installer/signing.json` exists. Later phases add their parts to it (ripgrep,
  the language servers, the agents).
- [ ] `--version` (Phase 1 has none): add it to `StartupOptions` and `Utils/Constants/CommandLine.cs`,
  printing the version and exiting before `Program.Main` claims the single instance.
- [ ] `Test-Installer.ps1`: installs the built installer silently into a temporary folder, for all users
  (it asks for administrator rights) and with `/CURRENTUSER`, checks the files and the `PATH` entry,
  runs the installed `punctum.exe --smoke`, runs `bin\punc.cmd --version`, uninstalls, and checks that
  everything is gone but the user's settings.
- [ ] `installer/README.md`: how to build and test the installer, what it needs (Inno Setup, the signing
  configuration, `keys/`), and how a release is built (Task 11).
- [ ] validation commands pass, including `./installer/Build-Installer.ps1 -AllowDirty` and
  `./installer/Test-Installer.ps1`

### Task 10: Update through NetSparkle

#### Files
- Create: `src/Punctum/Services/UpdateService.cs`, `src/Punctum/Services/IUpdateService.cs`,
  `src/Punctum/Services/UpdateInfo.cs`, `src/Punctum/Services/UpdateCheckResult.cs`,
  `src/Punctum/Ui/Dialogs/UpdateDialog.cs`, `src/Punctum/Services/Configuration/UpdateSettings.cs`
- Modify: `src/Punctum/Punctum.csproj`, `CommandCatalog.cs`, `src/Punctum/Utils/Constants/App.cs` (the
  appcast URL and the public key's place), `src/Punctum/Ui/SettingsPages/GeneralSettingsPage.cs`,
  `src/Punctum/Services/Configuration/AppSettings.cs` (the `updates` section),
  `src/Punctum/Services/SettingsJsonContext.cs`
- Create: `tests/Punctum.Tests/Services/UpdateServiceTests.cs`, `tests/Punctum.Tests/Ui/Dialogs/UpdateDialogTests.cs`

#### Steps
- [ ] Add `NetSparkleUpdater.SparkleUpdater` at Ondine's version (3.1.0, or a later one if needed) and
  check it publishes under Native AOT with no warning. If it doesn't, mark this step ⚠️ and use only what
  Punctum needs of it (the appcast's format and Ed25519 verification, both small) in a class of its own,
  recording why; the rest of the task is the same.
- [ ] `UpdateService`, following Ondine's: checks the appcast (Help, Check for Updates; and once a day in
  the background when `updates.checkAutomatically` is on, the default), verifies the Ed25519 signature
  with the public key in `App` (Task 11 puts the real one there; until then the check refuses every
  appcast and logs why), compares versions, downloads the installer to a temporary folder and verifies
  it. A failure says so in one sentence on a manual check and only logs on a background one.
- [ ] A background check that finds a new version posts a notification, "Punctum X.Y.Z is available.",
  with Install, which opens `UpdateDialog`, and Skip This Version; one that finds nothing says nothing.
  A manual check opens `UpdateDialog` at once, or says "Punctum is up to date."
- [ ] `UpdateDialog`: "Punctum X.Y.Z is available. You have A.B.C." with the release notes in a
  read-only text box (`EnableFocusFromKeyboard`), buttons Install, Remind Me Later and Skip This
  Version; Escape is Remind Me Later. Install downloads with a progress bar whose value the screen reader
  can read, then saves every window's session and backups (hot exit), starts the installer silently with
  a flag that restarts Punctum after it, and exits. For a per-machine install, Windows asks for
  administrator rights first; the dialog says so beside the Install button.
- [ ] tests: a signed test appcast (a test key generated in the test) with a newer, the same and an older
  version; a bad signature refused; a failed download keeps the app running; the background check's
  notification and its actions; the dialog's MSAA names and Escape; the session saved before the
  installer starts (a fake starter)
- [ ] validation commands pass, including `./scripts/Test-Publish.ps1`

### Task 11: Release by hand

#### Files
- Create: `CHANGELOG.md`, `changelogs/<X.Y.Z>.md`
- Modify: `installer/Build-Installer.ps1` (`-Appcast` and `-Deploy`, from Ondine's),
  `src/Punctum/Utils/Constants/App.cs` (`UpdatePublicKey`), `installer/README.md`, `GitVersion.yml` (if
  the previews are 0.x)

#### Steps
- [ ] Generate Punctum's key pair here, once, with NetSparkle's own command, as Ondine's and SIC!'s were:
  `dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator`, then
  `netsparkle-generate-appcast --generate-keys --key-path keys` (`keys/` is gitignored). Put the `.pub`
  file's contents into `App.UpdatePublicKey`. Tell the user to back up `keys/NetSparkle_Ed25519.priv`
  off the machine before the first release (losing it strands every installed copy), and, on another
  machine, to restore it into `keys/` rather than make a new pair. Never commit it, never send it
  anywhere.
- [ ] `Build-Installer.ps1 -Appcast`, from Ondine's: after Authenticode signing (the Ed25519 signature
  covers the signed installer's bytes), writes `appcast.xml` and its signature to `installer/Output/`,
  with the release notes from `changelogs/<X.Y.Z>.md` (a `<X.Y.Z.N>.md` first if there is one); it
  refuses a key that isn't `App.UpdatePublicKey`, and an unsigned release without `-NoSign`. `-Deploy`
  implies `-Appcast` and uploads the installer, its signature and the appcast over SCP to the host in
  `installer/deploy.json`, for the appcast URL `App` names. Later phases add their parts to the build
  (ripgrep in Phase 3, the language servers in Phase 4, the agents from CI's artifacts in Phase 5).
- [ ] `CHANGELOG.md` and `changelogs/<X.Y.Z>.md`: the first preview's notes, in plain sentences, for
  users; each later release adds its own.
- [ ] CLAUDE.md gets a "Releasing" section, as Ondine's: by hand, CI never builds a release; back up the
  key before the first release; the steps in Release, step by step, below.
- [ ] Build a trial release without `-Deploy`, install it with `Test-Installer.ps1`, and check that a
  locally served appcast offers it to an older build. Then the user decides the first preview's version
  (the Decisions' `next-version`) and releases it as the steps say.
- [ ] validation commands pass

### Task 12: Update documentation

#### Steps
- [ ] README: installing and updating Punctum, the `punctum` and `punc` commands, the interface
  languages, the bottom pane and notifications with their shortcuts; building the installer.
- [ ] CLAUDE.md: the installer and its layout, and that Punctum never writes beside `punctum.exe`;
  notifications (what goes there, what stays a dialog, announced once); updates and the key; Releasing
  (Task 11).
- [ ] Tick Phase 2 in `docs/plans/000-master-plan.md`, and change later phases if this one changed them.
- [ ] validation commands pass

## Technical details

### Installed layout

What this phase installs, and what later phases add:

```
Punctum\
  punctum.exe
  rg.exe                                        Phase 3
  agent\linux-x64\punctum-agent, rg             Phase 5
  agent\linux-arm64\punctum-agent, rg           Phase 5
  agent\linux-musl-x64\punctum-agent, rg        Phase 5
  servers\<language>\ (the server's files)      Phase 4
  servers\runtimes\node\, java\                 Phase 4
  bin\punctum.cmd, punc.cmd, punctum, punc
  manual\<language>\index.html, ...             Phase 7
  LICENSE, THIRD-PARTY-NOTICES.md
```

Downloaded later, per user (Phases 3 and 4): `%LOCALAPPDATA%\Oire\Punctum\tools\ripgrep\<version>\`,
`%LOCALAPPDATA%\Oire\Punctum\tools\servers\<language>\<version>\`.

### Release, step by step

By hand on the maintainer's machine, as Ondine's CLAUDE.md says:

1. On `master`, every change merged: update the catalogs (every new string translated in all five, no
   fuzzy entries), write `changelogs/<X.Y.Z>.md` and move `CHANGELOG.md`'s `[Unreleased]` entries under
   the version; commit, so the tree is clean.
2. `./installer/Build-Installer.ps1 -Appcast` (try the installer), then `-Deploy`: it signs
   `punctum.exe`, the installer and its uninstaller, writes the appcast and its Ed25519 signature, and
   uploads them. The file names carry the version, `punctum-v0.1.0.7-setup.exe`.
3. Tag that commit with the same four-part version and push the tag:
   `git tag -s v0.1.0.7 -m "Release 0.1.0.7"`, then `git push origin v0.1.0.7`; add the version's link
   at the end of `CHANGELOG.md`.
4. Create the GitHub release from the tag with the installer from `installer/Output/`
   (`gh release create`, the notes from `changelogs/<X.Y.Z>.md`).
5. Open the next cycle on the next commit, never on the release commit: a three-part tag, "Start
   development of version X.Y.Z".

## Post-completion

- **Before the first release, by the user**: back up `keys/NetSparkle_Ed25519.priv` off the machine.
- **Manual check with JAWS and NVDA, by the user**: install, the privileges dialog, uninstall; an update
  from one preview to the next, from the notification and from Help, Check for Updates; the
  Notifications page; the interface in the languages they read, Hebrew mirrored.
- The repository can go public as soon as Tasks 2 and 3 are done; when is the user's decision.
- Phase 3's plan (`004-navigation-and-search.md`) was written before this phase: it no longer builds the
  bottom pane, and its missing-ripgrep message becomes a notification. Check its names against what this
  phase built, and update it before it starts.
