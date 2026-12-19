# Phase 6: release

## Overview

Phases 1 to 5 build the editor. This phase ships it: a trademark search for the name, an Inno Setup
installer (as Ondine's) that puts `punctum.exe`, ripgrep, the bundled language servers, the Linux agents
and the `punctum` and `punc` commands in place, updates through NetSparkle, a user manual, the interface in at least one language
besides English, a release workflow, and a release checklist run with JAWS and NVDA. It ends with the
master plan's "Done when" checked, and the repository ready to go public.

See `docs/plans/000-master-plan.md` for the binding decisions; its "Done when" is this phase's finish
line too.

**Written before Phases 1 to 5 landed.** This plan relies on what their plans (`002` to `006`, or their
copies in `completed/`) create: the published `punctum.exe` (`./scripts/Test-Publish.ps1`), the agents
(`./scripts/Publish-Agent.ps1`, the Linux CI jobs' artifacts), `./scripts/Get-Ripgrep.ps1`,
`./scripts/Measure-Performance.ps1`, `./scripts/Get-LanguageServers.ps1` and `docs/language-servers.md`
(which servers are bundled, their sizes, which are installer checkboxes), `StartupOptions` and `CommandLineRouter` (the command line),
`SettingsService` and the settings dialog, `SessionService` (hot exit), `CommandCatalog`. Before
Task 1, check each against the code and update this plan where they differ (mark the changes with
"➕").

## Done when

- [ ] the name Punctum has passed a trademark search, recorded, or the user has chosen what to do about
  a conflict
- [ ] the installer installs Punctum per user without administrator rights (or for all users), puts a
  `bin` folder on `PATH` with `punctum.cmd`, `punc.cmd` and extensionless `punctum` and `punc` shell
  scripts for Git Bash, ships `rg.exe`, every bundled language server with its runtime (the large ones
  as checkboxes, checked by default), and the Linux agents and `rg` builds, and uninstalls cleanly
- [ ] Help, Check for Updates and a daily check (a setting) find, verify and install a new version
  through NetSparkle, saving the session first (hot exit), with an accessible dialog
- [ ] the user manual exists, in English, opens from Help, User Manual (F1), and ships with the installer
- [ ] the interface is translated into at least one language, chosen in Settings, with no fuzzy or
  empty entries and unique mnemonics
- [ ] a four-part tag `vX.Y.Z.N` builds the installer, signed when the signing configuration is present,
  and a draft GitHub release with the appcast
- [ ] the release checklist has been run with JAWS and NVDA on the installed build, and the performance
  budgets hold in its measurements
- [ ] the master plan's "Done when" is ticked
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Punctum.slnx`
- test: `dotnet test --project tests/Punctum.Tests`
- Engine and agent tests: `dotnet test --project tests/Punctum.Engine.Tests`
- format check: `dotnet format Punctum.slnx --verify-no-changes`
- catalogs (from Task 3): `./src/Punctum/locale/scripts/Check-Catalogs.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- installer (from Task 6): `./installer/Build-Installer.ps1 -AllowDirty` for a trial build, then its
  silent install, smoke run and uninstall check (`./installer/Test-Installer.ps1`)
- measurements (not in CI, with JAWS running): `./scripts/Measure-Performance.ps1`

## Context

### Read first

- `CLAUDE.md` (Versioning: three-part tags open a cycle, the release commit gets a four-part tag;
  Localization; Dependencies).
- Ondine's release tooling, the model for this phase: `installer/ondine.iss`, `installer/Build-Installer.ps1`
  (publish, Inno Setup, Authenticode signing through Azure Artifact Signing when `installer/signing.json`
  exists, a NetSparkle Ed25519-signed appcast, `-Deploy` to the download server from
  `installer/deploy.json`), `installer/Languages/`, `installer/CodeDependencies.iss`; its
  `Services/UpdateService.cs` and the types beside it (NetSparkle 3.1.0 driven by Ondine's own UI);
  its CI's gettext step (`mlocati/gettext-iconv-windows`, checked against a SHA-256) and
  `locale/scripts/Check-Catalogs.ps1`; its CLAUDE.md's localization rules (catalogs at
  `locale/<code>/<Domain>.po` declared as `WxKitCatalog` items, `dotnet build -t:WxKitExtract` for the
  template, no fuzzy entries, unique mnemonics checked by `MnemonicTests`).
- NetSparkle (`github.com/NetSparkleUpdater/NetSparkle`, Oire keeps a fork): the UI-less core with a
  custom UI, Ed25519 signatures, `netsparkle-generate-appcast`.

### Decisions already made (do not revisit)

- **Installer**: Inno Setup, as Ondine's. Per-user install by default (`PrivilegesRequiredOverridesAllowed`
  lets the user choose all users), into `{autopf}\Oire\Punctum` (per user,
  `%LOCALAPPDATA%\Programs\Oire\Punctum`). Contents: `punctum.exe`; `rg.exe`; `agent\linux-x64\`,
  `agent\linux-arm64\` and `agent\linux-musl-x64\`, each with `punctum-agent` and `rg`; `servers\` with
  every bundled language server and `servers\runtimes\` with their runtimes (Phase 3); `bin\` with
  `punctum.cmd`, `punc.cmd`, `punctum` and `punc`; the manual; `LICENSE` and `THIRD-PARTY-NOTICES.md`.
  These are the paths Phases 2, 3 and 4 look for beside `punctum.exe`.
- **Language servers ship with Punctum** (the user's decision: ship the most we can). Each bundled server
  is an Inno Setup component. Small ones are always installed; a large one (over about 50 MB with its
  runtime, as `docs/language-servers.md` records) is a checkbox on the components page, checked by
  default, with its size shown, so a user short of disk space can leave it out. A shared runtime is
  installed when any server that needs it is.
- **`PATH`**: the installer adds `bin` to the user's (or the machine's) `PATH` and removes it on
  uninstall, as VS Code's installer does, with a task the user can untick.
- **Settings, logs, sessions and backups are the user's**: the uninstaller leaves `%APPDATA%\Oire\Punctum`
  and `%LOCALAPPDATA%\Oire\Punctum` alone unless the user ticks "Also remove my settings".
- **Updates**: NetSparkle with Ed25519-signed appcasts, its core driven by Punctum's own WxKit dialog
  (never NetSparkle's WinForms or WPF UI). The Ed25519 private key never enters the repository.
- **Version numbers** come from GitVersion only; the release commit carries the four-part tag of the
  version it builds as (CLAUDE.md, "Versioning").
- **The agent and `punc` print English**: they're Linux console programs with no catalogs in v1.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths; interface
  changes add `AccessibilityInfo` checks and captured announcements.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Secrets (signing configuration, the Ed25519 key, deploy credentials) live outside the repository, in
  gitignored files and CI secrets, with `.example` files committed beside them, as Ondine does.
- Follow CLAUDE.md throughout. When scope changes, update this plan: new tasks get a "➕" prefix,
  blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Search for trademarks on the name (gate)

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

### Task 2: Get the repository ready to go public

#### Files
- Modify: `docs/plans/**`, `CLAUDE.md`, `README.md`, anything else the search finds
- Create: `SECURITY.md`

#### Steps
- [ ] Find every mention of private repositories, private tools and local paths in committed files (the
  Ondine references in `docs/plans` above all, which Phase 0's post-completion noted), and replace each
  with a public reference or a plain description ("Oire's own conventions"), or, if the user prefers,
  record in CLAUDE.md that `docs/plans` is exempt. Ask the user which before editing.
- [ ] `SECURITY.md`: how to report a vulnerability privately (GitHub's private reporting), which
  versions get fixes.
- [ ] README: a first paragraph for strangers (what Punctum is, for whom, a short feature list), how to
  install, how to build, how to contribute, the license.
- [ ] validation commands pass

### Task 3: Set up the translation catalogs

#### Files
- Create: `src/Punctum/locale/Punctum.pot`, `src/Punctum/locale/scripts/Check-Catalogs.ps1`
- Modify: `src/Punctum/Punctum.csproj` (the `WxKitCatalog` items), `.github/workflows/dotnet.yml` (the
  gettext step), `.gitignore` (`.mo` files)
- Create: `tests/Punctum.Tests/Localization/TranslationCatalogTests.cs`, `MnemonicTests.cs`

#### Steps
- [ ] Extract the template with `dotnet build -t:WxKitExtract` into `src/Punctum/locale/Punctum.pot`;
  check that every string the user sees is in it (search the code for string literals shown to the user
  outside `_()`, and fix what's found). Engine strings the user sees, if any, get the Engine's own `_`
  as CLAUDE.md says.
- [ ] CI installs gettext as Ondine's workflow does (pinned release, SHA-256 checked) so the build compiles
  and embeds the catalogs with `msgfmt`; it fails if the committed template is out of date with the code.
- [ ] `Check-Catalogs.ps1`: rejects fuzzy entries and empty translations in every catalog, as Ondine's
  does. `TranslationCatalogTests` checks each catalog loads and is complete; `MnemonicTests` checks
  mnemonics are unique per menu level and per window and tab in every language (every menu built from
  `CommandCatalog`, every dialog), wxWidgets' stock buttons included.
- [ ] The settings' interface language lists English and every catalog's language, each in its own name
  ("Українська", "Русский", "Français"). ➕ Phase 1 built it
  (`src/Punctum/Utils/InterfaceLanguages.cs`, the General page, "System" first): check it lists the
  new catalogs, rather than build it.
- [ ] ➕ WxKit 0.2.0-preview.5's own defaults differ from the layout above: catalogs as
  `po/<language>.po` with no `WxKitCatalog` items, the template as `po/<domain>.pot`
  (`WxKitTranslationTemplate` moves it), `-t:WxKitUpdateCatalogs` to merge it into the catalogs, and
  a catalog check of its own (`WxKitCheckCatalogs`) at build time. Pick one layout before this task.
- [ ] validation commands pass, including `Check-Catalogs.ps1`

### Task 4: Translate the interface

#### Files
- Create: `src/Punctum/locale/<code>/Punctum.po` for each language the user chooses

#### Steps
- [ ] Ask the user which languages ship in v1 (at least one; Ondine ships Ukrainian, Russian, French,
  German and Hebrew) and who translates or reviews each.
- [ ] For each, create the catalog from the template, translated in full, in short plain sentences as
  the English is; keep placeholders and shortcuts; give every menu and window unique mnemonics.
- [ ] Start the app in each language and check by ear with JAWS or NVDA that menus, dialogs and
  announcements read naturally; record anything awkward and fix it.
- [ ] tests: `TranslationCatalogTests` and `MnemonicTests` pass for every catalog
- [ ] validation commands pass, including `Check-Catalogs.ps1`

### Task 5: Write the `bin` commands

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

### Task 6: Build the installer

#### Files
- Create: `installer/punctum.iss`, `installer/Build-Installer.ps1`, `installer/Test-Installer.ps1`,
  `installer/Languages/Custom.<code>.isl` (English and each Task 4 language), `installer/signing.example.json`,
  `installer/deploy.example.json`
- Modify: `.gitignore` (`installer/signing.json`, `installer/deploy.json`, `keys/`, `installer/Output/`)

#### Steps
- [ ] `punctum.iss`, from Ondine's: the Decisions' install folder, privileges and contents; a components
  page for the language servers as the Decisions describe (each component labeled with the language and
  the server, "Kotlin (Kotlin language server and its Java runtime)", and its size; the page readable with
  JAWS and NVDA, which the manual check confirms), with the runtimes as dependent components; Start menu
  shortcut; the `PATH` task (on by default); an optional "Add 'Open with Punctum' to File Explorer's
  menu" task for files and folders (off by default), removed on uninstall; the "Also remove my settings"
  choice on uninstall; the installer's languages; Inno Setup's own accessibility kept (no custom pages
  without labels).
- [ ] `Build-Installer.ps1`, from Ondine's: refuses a dirty tree unless `-AllowDirty`; publishes the app
  (`Test-Publish.ps1`); takes the agents from `artifacts/agent/<rid>/` (built by `Publish-Agent.ps1` or
  downloaded from CI's artifacts with `-AgentArtifacts <folder>`) and fails if any RID is missing; runs
  `Get-Ripgrep.ps1` for `rg.exe` and the Linux `rg` builds and `Get-LanguageServers.ps1` for the
  servers; builds the installer with Inno Setup's `ISCC`;
  signs `punctum.exe`, the installer and the uninstaller when `installer/signing.json` exists.
- [ ] `Test-Installer.ps1`: installs the built installer silently into a temporary folder, checks the
  files and the `PATH` entry, that every language server is there with all components, and that a large
  one is left out when its component is unticked (`/COMPONENTS=`), runs the installed `punctum.exe --smoke`, runs `bin\punc.cmd --version`
  (➕ Phase 1 didn't: add `--version` to `StartupOptions` and `Utils/Constants/CommandLine.cs`,
  printing the version and exiting before `Program.Main` claims the single instance), uninstalls, and
  checks that everything is gone but the user's settings.
- [ ] validation commands pass, including `./installer/Build-Installer.ps1 -AllowDirty` and
  `./installer/Test-Installer.ps1`

### Task 7: Update through NetSparkle

#### Files
- Create: `src/Punctum/Services/UpdateService.cs`, `src/Punctum/Services/IUpdateService.cs`,
  `src/Punctum/Services/UpdateInfo.cs`, `src/Punctum/Services/UpdateCheckResult.cs`,
  `src/Punctum/Ui/Dialogs/UpdateDialog.cs`, `src/Punctum/Services/Configuration/UpdateSettings.cs`
- Modify: `src/Punctum/Punctum.csproj`, `CommandCatalog.cs`, `src/Punctum/Utils/Constants/App.cs` (the
  appcast URL), `src/Punctum/Ui/SettingsPages/GeneralSettingsPage.cs`, ➕
  `src/Punctum/Services/Configuration/AppSettings.cs` (the `updates` section),
  `src/Punctum/Services/SettingsJsonContext.cs`
- Create: `tests/Punctum.Tests/Services/UpdateServiceTests.cs`, `tests/Punctum.Tests/Ui/Dialogs/UpdateDialogTests.cs`

#### Steps
- [ ] Add `NetSparkleUpdater.SparkleUpdater` at Ondine's version (3.1.0, or a later one if needed) and
  check it publishes under Native AOT with no warning. If it doesn't, mark this step ⚠️ and use only what
  Punctum needs of it (the appcast's format and Ed25519 verification, both small) in a class of its own,
  recording why; the rest of the task is the same.
- [ ] `UpdateService`, following Ondine's: checks the appcast (Help, Check for Updates; and once a day in
  the background when `updates.checkAutomatically` is on, the default), verifies the Ed25519 signature,
  compares versions, downloads the installer to a temporary folder and verifies it. A background check
  that finds nothing says nothing; a manual one says "Punctum is up to date."; a failure says so in one
  sentence on a manual check and only logs on a background one.
- [ ] `UpdateDialog`: "Punctum X.Y.Z is available. You have A.B.C." with the release notes in a
  read-only text box, buttons Install, Remind Me Later and Skip This Version; Escape is Remind Me Later.
  Install downloads with a progress bar whose value the screen reader can read, then saves every window's
  session and backups (hot exit), starts the installer silently with a flag that restarts Punctum after
  it, and exits.
- [ ] tests: a signed test appcast (a test key generated in the test) with a newer, the same and an older
  version; a bad signature refused; a failed download keeps the app running; the dialog's MSAA names and
  Escape; the session saved before the installer starts (a fake starter)
- [ ] validation commands pass, including `./scripts/Test-Publish.ps1`

### Task 8: Release from a tag

#### Files
- Create: `.github/workflows/release.yml`
- Modify: `installer/Build-Installer.ps1` (an `-Appcast` mode writing the signed `appcast.xml`)

#### Steps
- [ ] `release.yml`, on a pushed four-part tag `v*.*.*.*`: checks out with `fetch-depth: 0`; checks that
  GitVersion's version equals the tag; builds the three agents (the Linux jobs from Phase 4, reused); on
  `windows-latest`, installs Inno Setup and gettext, fetches the language servers, runs `Build-Installer.ps1 -Appcast` with the agents'
  artifacts, signing when the signing secrets exist, and the appcast signed with the Ed25519 key from a
  secret; runs `Test-Installer.ps1`; creates a draft GitHub release with the installer, the appcast and
  the release notes from `CHANGELOG.md`.
- [ ] The user publishes the draft; `-Deploy` (from Ondine's script) uploads to the download server when
  `installer/deploy.json` is set up, for the appcast URL `App` names.
- [ ] Document the secrets the workflow needs in `installer/README.md` (names only, never values).
- [ ] Run it once on a trial tag in a fork or on a throwaway tag the user agrees to, and delete the draft
  afterward.
- [ ] validation commands pass

### Task 9: Write the user manual

#### Files
- Create: `docs/manual/` (the manual's source and built HTML)
- Modify: `CommandCatalog.cs` (Help, User Manual), `installer/punctum.iss` (ship it)

#### Steps
- [ ] Write the manual with the `write-manual` skill, in English: getting started, the window and its
  panes, editing, files and encodings, Find and Replace, search, Quick Open and the command palette,
  IntelliSense, WSL and SSH, the command line, settings, keyboard shortcuts (every command from
  `CommandCatalog`), troubleshooting (where the logs are, missing language servers, missing ripgrep).
  Accessible HTML: one `h1`, headings in order, tables with headers, no meaning in color alone.
- [ ] Help, User Manual (F1) opens the shipped manual (`manual\index.html` beside `punctum.exe`) in the default
  browser, or the online copy when it's not there. ➕ Never in-process: no WebView2 in Punctum's
  process (CLAUDE.md). Phase 1's `CommandCatalog` refuses F1 for every command (`HelpKey`), so this
  task lets Help, User Manual alone take it.
- [ ] Generate the shortcut table from `CommandCatalog` (a test that fails when the manual's table and the
  catalog disagree), so the manual can't fall behind the menus.
- [ ] validation commands pass

### Task 10: Write the release checklist and the changelog

#### Files
- Create: `docs/release/checklist.md`, `CHANGELOG.md`

#### Steps
- [ ] `checklist.md`: before a release (versions, the template up to date, catalogs complete, budgets
  measured), the manual check with JAWS and with NVDA on the installed build (gathered from every phase's
  post-completion check: the editor and coloring, tabs, explorer, Find and Replace, search, Quick Open,
  the palette, IntelliSense, problems, method navigation, WSL, SSH, `punc`, hot exit, updates, each
  translation's menus), Narrator for the editor and the dialogs, and tagging and publishing as CLAUDE.md
  says.
- [ ] `CHANGELOG.md`: the first version's notes, in plain sentences, for users.
- [ ] validation commands pass

### Task 11: Run the checklist and close v1

#### Files
- Modify: `docs/plans/000-master-plan.md`, `docs/release/checklist.md` (results), the measurements'
  document

#### Steps
- [ ] Run `./scripts/Measure-Performance.ps1` with JAWS running on the release candidate; every budget
  (window under 300 ms, keystroke under 16 ms on 5,000 lines, first search result under 200 ms on 10,000
  files) holds, or the miss is recorded and the user decides.
- [ ] The user runs the checklist with JAWS and NVDA on the installed build; a sighted person runs the
  master plan's scenario (open a local, a WSL and an SSH project, edit with coloring and completions,
  search, save, without help). Record both, with what each found and what was fixed.
- [ ] Tick the master plan's "Done when" items that hold, and Phase 6.
- [ ] validation commands pass

## Technical details

### Installed layout

```
Punctum\
  punctum.exe
  rg.exe
  agent\linux-x64\punctum-agent, rg
  agent\linux-arm64\punctum-agent, rg
  agent\linux-musl-x64\punctum-agent, rg
  servers\<language>\server.json and the server's files
  servers\runtimes\node\, java\ (when a bundled server needs them)
  bin\punctum.cmd, punc.cmd, punctum, punc
  manual\index.html, ...
  LICENSE, THIRD-PARTY-NOTICES.md
```

### Release, step by step

1. The release commit is on `master`, CI green, the changelog written.
2. Tag it `vX.Y.Z.N`, the version GitVersion builds that commit as; push the tag.
3. `release.yml` builds, signs, tests the installer, and makes a draft release with the appcast.
4. The user runs the checklist on the draft's installer, then publishes the release and deploys the
   appcast.
5. The next commit gets the next cycle's three-part tag, "Start development of version X.Y.Z".

## Post-completion

- The repository goes public when the user decides; check that CI, the release workflow and the README
  read right for strangers.
- Announce the release where the user chooses (screen reader communities, the Oire site).
- Report the findings recorded during v1 upstream if not done yet: to Vispero (JAWS), to wxWidgets and
  WxKit, to TextMateSharp.
