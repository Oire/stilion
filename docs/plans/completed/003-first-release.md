# Phase 2: first release

## Overview

Phase 1 made Stilion an editor the maintainer wants to use every day. This phase makes it installable
and keeps it up to date, so daily use starts now rather than at the end of v1 (the user's decision,
2026-12-20). It covers a trademark search for the name (the app was called Punctum until then), the
repository made ready to go public, the bottom pane with a Notifications page, the interface in French,
German, Russian, Ukrainian and Hebrew (Hebrew right to left), the `stilion` command, an Inno Setup installer
(as Ondine's), updates through NetSparkle, and installers built by hand on the maintainer's machine, as
Ondine's and SIC!'s are.

**Nothing is distributed before v1** (the user's decision, 2026-12-22): there are no 0.x versions and no
previews. Installers are simply built as 1.0.0.N, whatever N is, with no tag, no GitHub release and no
upload; the first distributed release is v1's own (Phase 7).

The release work used to be the last phase. It was split on 2026-12-20: this phase takes what makes
Stilion installable and updatable, and Phase 7 (`008-release.md`) keeps the user manual, the release
checklist and closing v1. The phases between add their own parts to the installer: ripgrep (Phase 3),
the language servers (Phase 4) and the Linux agents (Phase 5).

See `docs/plans/000-master-plan.md` for the binding decisions.

**Written after Phase 1 landed**, from the release plan written on 2026-12-12. It relies on what Phase
1 built: the published `stilion.exe` (`./scripts/Test-Publish.ps1`), `StartupOptions` and
`CommandLineRouter`, `SettingsService` and the settings dialog, `InterfaceLanguages`,
`SessionService` (hot exit), `CommandCatalog`, `MainWindow`, `PaneNavigator`, `SideBarSplitter` (➕ `PaneSplitter` now).
Before Task 1, check each against the code and update this plan where they differ (mark the changes
with "➕").

➕ Checked on 2026-12-22 (Task 1): each of these exists under the name given here. Where a later task
named a file or a member differently from the code, or left out one that it has to change, the task now
says so, marked "➕".

## Done when

- [x] the name Punctum has passed a trademark search, recorded, or the user has chosen what to do about
  a conflict: the app is renamed to Stilion
- [x] committed files name no private repository, private tool or local path, or the user has chosen
  how the plans are handled; Claude has told the user that the repository can go public (Task 3)
- [x] Stilion uses WxKit 0.2.0-preview.7 or later, and every workaround it makes moot is gone
- [x] the bottom pane exists (View, Panel), with a Notifications page (View, Notifications, Ctrl+K N)
  whose notifications carry their own actions; a new notification is announced once and never moves the
  focus; while no Stilion window is active it comes as a Windows notification instead, unless the user
  turns that off
- [x] the interface is translated into French, German, Russian, Ukrainian and Hebrew, chosen in Settings,
  with no fuzzy or empty entries and unique mnemonics; in Hebrew the window is laid out right to left
  while the editor stays left to right
- [x] the installer installs Stilion for all users into Program Files by default (or for the current user
  alone, if they choose), puts a `bin` folder on `PATH` with `stilion.cmd` and an extensionless
  `stilion` shell script for Git Bash, and uninstalls cleanly
- [x] Help, Check for Updates and a daily check (a setting) find, verify and install a new version
  through NetSparkle, saving the session first (hot exit); a background check that finds one posts a
  notification
- [x] `./installer/Build-Installer.ps1 -Appcast` builds a signed installer and an appcast signed with
  Stilion's own Ed25519 key, whose private half stays in the gitignored `keys/` on the maintainer's
  machine; an installed build updates itself to a newer one from a locally served appcast, with the
  release notes in the interface language. ➕ The Ed25519 signatures are proved; signing the programs for Windows
  (Authenticode) is written, but untried, since there is no `installer/signing.json` yet
- [x] all validation commands pass

➕ **Checked on the maintainer's computer on 2026-12-23**, with the user's agreement and JAWS running:

- `Test-Installer.ps1` with 1.0.0.46: all 95 checks, for one user and for every user, and `PATH` and the settings as before.
- A real update, for one user, from a build served on that computer: one that couldn't be installed, told when Stilion
  opened again, then one that worked. The unsaved tab came back both times.
- A Windows notification from an installed copy, once, and not announced as well. The first try failed, because
  wxWidgets doesn't read the identity Inno Setup writes into a shortcut (wxWidgets/wxWidgets#27619);
  `ToastPresenter` works around it.
- The silence tests with `-OnDesktop`: all 6.
- `Measure-Performance.ps1`: an empty start in 233 ms (331 ms the first time after publishing, over the 300 ms budget, as
  before this phase); every coloring and typing budget met.

Not checked: activating a Windows notification, an update for every user, Windows' administrator question (it never
shows on that computer), and what is under Post-completion.

## Validation commands

- build: `dotnet build Stilion.slnx`
- test: `./scripts/Test-App.ps1`
- Engine tests: `dotnet test --project tests/Stilion.Engine.Tests`
- format check: `dotnet format Stilion.slnx --verify-no-changes`
- catalogs (from Task 6): `./scripts/Check-Catalogs.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- installer (from Task 9): `./installer/Build-Installer.ps1 -AllowDirty` for a trial build, then its
  silent install, smoke run and uninstall check (`./installer/Test-Installer.ps1`)

## Context

### Read first

- The conventions: `CLAUDE.md` (above all Versioning, Localization, Dependencies, and the accessibility
  rules on commands, focus and announcements), and from `docs/architecture/`:
  - `coloring.md` and `editor.md`: before Task 1a, which removes workarounds they describe, and Task 6,
    which sets the editor left to right.
  - `files-and-session.md`: before Task 1a (the session's end, the single instance), Task 4 (the pane's
    place in the session), Task 5 (auto save's failure, the settings), Task 8 (the command line), Task 9
    (`--version`) and Task 10 (the session saved before an update).
  - `testing.md`: before writing any test in `tests/Stilion.Tests`.
- Ondine's release tooling (`github.com/Oire/ondine`), the model for this phase:
  `installer/ondine.iss`, `installer/Build-Installer.ps1` (publish, Inno Setup, Authenticode signing
  through Azure Artifact Signing when `installer/signing.json` exists, a NetSparkle Ed25519-signed
  appcast with the key in the gitignored `keys\`, `-Deploy` to the download server from
  `installer/deploy.json`), `installer/Languages/`; its `Services/UpdateService.cs` and the types
  beside it (NetSparkle 3.1.0 driven by Ondine's own UI). Ondine publishes with Native AOT, as Stilion
  does, so its installer has no .NET runtime and no `CodeDependencies.iss`, and neither has Stilion's.
- SIC!'s release notes in the interface language (`github.com/Oire/sic`, #120), the model for Task 10's:
  `src/Sic/Services/LocalizedAppCastGenerator.cs` (puts the notes in the interface language in place of
  the item's English `<description>` before NetSparkle parses the appcast),
  `src/Sic/Utils/ReleaseNotes.cs` (Markdown or HTML as plain text, for a read-only text box),
  `installer/AppcastNotes.psm1` (adds each translation to the appcast as `<oire:notes xml:lang="de">` and
  signs it again), their tests, and "Release notes" in its CLAUDE.md.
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

- **Installer**: Inno Setup, as Ondine's. For all users by default, into `{autopf}\Oire\Stilion`
  (Program Files), with administrator rights (the user's decision, 2026-12-20); Inno Setup's
  privileges dialog (`PrivilegesRequiredOverridesAllowed=dialog`) lets the user install for the current
  user alone instead, into `%LOCALAPPDATA%\Programs\Oire\Stilion`. A per-machine install asks for
  administrator rights (UAC) for every update too, since the updater runs the installer. Contents in
  this phase: `stilion.exe`; `bin\` with `stilion.cmd` and `stilion`; `LICENSE` and
  `THIRD-PARTY-NOTICES.md`. Later phases add `rg.exe` (Phase 3); `servers\` with the bundled language
  servers and `servers\runtimes\` with their runtimes (Phase 4); `agent\linux-x64\`,
  `agent\linux-arm64\` and `agent\linux-musl-x64\`, each with `stilion-agent` and `rg` (Phase 5); and
  `manual\` (Phase 7). These are the paths those phases look for beside `stilion.exe` (see Technical
  details).
- **Stilion never writes beside `stilion.exe`.** Program Files isn't writable without administrator
  rights, so whatever the app downloads later (ripgrep, language servers; Phases 3 and 4) goes under
  `%LOCALAPPDATA%\Oire\Stilion\tools\`, per user, as the machine's own files do. Not `%ProgramData%`:
  all it would add is one copy shared between several users of a computer, which is rare, and the
  user's own folder needs no permissions set up.
- **`PATH`**: the installer adds `bin` to the machine's `PATH` (or the user's, for a per-user install)
  and removes it on uninstall, as VS Code's installer does, with a task the user can uncheck.
- **Settings, logs, sessions and backups are the user's**: the uninstaller leaves `%APPDATA%\Oire\Stilion`
  and `%LOCALAPPDATA%\Oire\Stilion` alone unless the user checks "Also remove my settings".
- **Updates**: NetSparkle with Ed25519-signed appcasts, its core driven by Stilion's own WxKit dialog
  (never NetSparkle's WinForms or WPF UI). The release notes show as plain text in the interface
  language, as SIC!'s do. Stilion has its own key pair, generated with
  `netsparkle-generate-appcast --generate-keys` in the release task, as Ondine's and SIC!'s were. The
  pair lives in the gitignored `keys/` on the maintainer's machine, its private half backed up off the
  machine by the user; it's never committed and never stored anywhere else, CI included (the user's
  practice). The public half in `App.UpdatePublicKey` never changes: installed copies accept only
  updates signed with it.
- **No updater library of Oire's own for now** (➕ 2026-12-22, Claude's recommendation on the user's
  question). Most of an updater differs from app to app: SIC! implements NetSparkle's UI factory, Ondine
  drives NetSparkle's core and binds its connections to the VPN, and Stilion posts a notification and
  saves the session first. What is the same is small, SIC!'s two classes and one PowerShell module for
  localized notes, about 300 lines; Stilion copies them, with its names changed. When Ondine takes
  localized notes too, a third copy, those three pieces become a small package, and nothing more does.
- **Installers are built by hand** on the maintainer's machine, as Ondine's are: CI never builds one to
  distribute (it has no key). `Build-Installer.ps1 -Appcast` builds, signs and writes the appcast.
  `-Deploy`, which uploads it, is written in this phase but first used in Phase 7, as are the tag and the
  GitHub release (Release, step by step).
- **Version numbers** come from GitVersion only (CLAUDE.md, "Versioning"). The repository has no tag, and
  `next-version: 1.0.0` in `GitVersion.yml` stands in for the first cycle's tag, as in Ondine: every
  build is 1.0.0.N, N counting the commits, up to and including v1's release. No `v1.0.0` tag is ever
  made: it would start N again from 0, and the installed copies would take every later build for an
  older one. The first tag is v1's four-part release tag (Phase 7).
- **Languages** (the user's decision, 2026-12-20): French, German, Russian, Ukrainian and Hebrew, at
  least. Claude translates them, following the terms of VS Code's own translations and other editors and
  codebases; the user reviews only where something clashes. From this phase on, every task that adds or
  changes a string the user sees updates every catalog in the same task, so no catalog falls behind.
- **Right to left**: in Hebrew, the window, its panes and dialogs are laid out right to left, as
  Ondine's are (`Application.LayoutDirection`); the editor, and fields that hold code, paths, globs or
  shortcuts, stay left to right.
- **Notifications**: a page of the bottom pane, as VS Code's notification center is, for what the user
  may act on later rather than at once: an update available, a missing tool to download, a stopped
  language server to restart, a lost connection to retry. Each notification is a short sentence with
  its own actions (buttons); posting one is announced once and changes the status bar's count, and
  never opens the pane or moves the focus. While no Stilion window is active, a Windows notification (a
  toast) takes the announcement's place, since screen readers read it themselves; a setting, on by
  default (the user's decision, 2026-12-22), turns these off. A question that needs an answer now (save
  changes, a file changed on disk while edited here) stays a dialog.
- **The repository's community files are Oire's**: no `SECURITY.md`, `CONTRIBUTING.md` or
  `CODE_OF_CONDUCT.md` of Stilion's own; GitHub shows the organization's from `github.com/Oire/.github`.
- **The agent and the remote `stilion` command print English**: they're Linux console programs with no
  catalogs in v1.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths; interface
  changes add `AccessibilityInfo` checks and captured announcements.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Secrets (signing configuration, the Ed25519 private key, deploy credentials) live outside the
  repository, in gitignored files on the maintainer's machine (`installer/signing.json`,
  `installer/deploy.json`, `keys/`), with `.example` files committed beside the configuration, as
  Ondine does. None of them goes to CI.
- CLAUDE.md's rules apply throughout. Before each task, read in full the `docs/architecture/` files that
  "Read first" gives for it; a task that makes one of them wrong updates it in the same change.
- When scope changes, update this plan: new tasks get a "➕" prefix,
  blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Check the plan against the code, and renumber the phases in code comments

#### Files
- Modify: this plan where Phase 1 named or built something differently; code comments that name a
  phase (`src/`, `tests/`, `scripts/`)

#### Steps
- [x] Check every type and file this plan names against the code (see "Written after Phase 1 landed"),
  and mark what differs with "➕".
- [x] The phases were renumbered on 2026-12-20 (this phase came in as Phase 2): every comment in the code
  that names Phase 2 to 6 meant the old numbers. Read each, and change it to the new number (search
  became Phase 3, language servers 4, agent and WSL 5, SSH 6, the release 7). ➕ The four comments about
  the bottom pane (`MainWindow`, `PaneNavigator`, `SideBarSplitter`, `PaneNavigatorTests`) still say
  Phase 2: it moved out of search into this phase.
- [x] validation commands pass

### ➕ Task 1a: Move to the latest WxKit prerelease and drop the workarounds it makes moot

0.2.0-preview.7 (2026-12-21) is the latest, and the last preview its release notes announce for 0.2.0;
take 0.2.0 itself if it's out by then. Previews 6 and 7 carry most of what plan 002's "Waiting
upstream" section (`docs/plans/completed/002-local-editor-core.md`) waits for, and preview 7 renames
many members.

#### Files
- Modify: `src/Stilion/Stilion.csproj`, everything that uses a renamed member, `CLAUDE.md`,
  `docs/architecture/*.md`,
  `docs/plans/completed/002-local-editor-core.md` ("Waiting upstream": what landed, what still waits)
- Delete, as the steps say: `src/Stilion/Coloring/Tom/TabStopSetter.cs`, `src/Stilion/Ui/FontFaces.cs`,
  `src/Stilion/Editing/RichEditOleCallback.cs`, `src/Stilion/Services/Session/EndSessionListener.cs`, and
  the tests of what goes
- ➕ What only those use goes with them: `src/Stilion/Editing/RichEditOle/` (three types) and
  `Utils/Constants/DataTransfer.cs` with `RichEditOleCallback`; `src/Stilion/Ui/LogFontW.cs` and its
  `NativeMethods` import with `FontFaces`; `src/Stilion/Coloring/Tom/TextRangeW.cs` with
  `EM_GETTEXTRANGE`. Check each for other uses first. `AutoIndenterTests` and `EditorFontTests` measure
  the tab stop through `TabStopSetter.Get` and `WidthInPoints`, so they need another way to read it.
  `ITextDocument` and `ITextRange` stay whole, for `TomDocument.Replace`.

#### Steps
- [x] Read the release notes of 0.2.0-preview.6 and preview.7, move the package, and fix the renames
  before removing anything, so a failure has one cause. Among them: `SetAccessibleName` is the property
  `AccessibleName`; `DiscardEdits()` is `IsModified = false`; `SetSelection`, `Replace`, `Remove` and
  `GetRange` take a `Range`; `Veto()` is `Cancel = true`; `SelectedIndex` replaces `Selection` on lists
  and notebooks; `SingleInstance`'s message is `Arguments`. Ondine has made the same move (#11).
  ➕ A copy started later now waits until the first one's GUI thread takes its command line, so the smoke
  run's hand-over check claims the name again off that thread, and the smoke run is asynchronous.
- [x] Remove, one at a time with the tests passing after each: `TabStopSetter` for `SetDefaultTabInterval`
  (wxkit#40); `FontFaces` for `FontEnumerator` (#41); `PrismAnnouncer`'s own check and catch for
  `Application.TryPost` (#43); `EditorPage`'s `DiscardEdits` after creating its editor (#47);
  `WindowMenu`'s rebuilding of the whole menu for `Menu.Insert` and `Delete` (#48); making a read-only
  editor editable while it's colored (#50); `SetMaxLength(0)` (#51); word wrap's own messages (#53);
  `EM_GETTEXTRANGE` (#54); `RichEditOleCallback` for `AcceptsOnlyPlainText` (#55), keeping the paste
  handler's turning VT and `\r` into `\n`; `FindDialog`'s hiding of windows for `Sizer.Show` (#56);
  `ExplorerPane`'s own nodes for `TreeCtrl.GetChildren` (#59), if nothing else needs them (➕ `ExplorerNode`
  also holds each item's path, name, kind and whether it's loaded, and sorts the tree, so at most its
  `Children` list can go);
  `EndSessionListener` for `Application.SessionEnding` and `SessionEnded` (#61);
  the early disposing of `SingleInstance` (#63); `TextColorizer`'s scrolling back (#66).
  ➕ All gone but two. `ExplorerNode.Children` stays: a child found through `TreeCtrl.GetChildren` in a
  folder of 5,000 took 76 ms in a Debug build, against 0.05 ms, and each change on disk looks for several.
  `SingleInstance` is still disposed as the last window goes: until `Application.Run` returns, the first
  copy goes on taking command lines nothing can open any more (shown with a small program), and WxKit's
  documentation asks for it.
  ➕ Gone too, being the same workarounds: View, Theme's rebuilding of the View menu (#48), the catches
  around `Application.Post` in `AutoSaver`, `DiskChangeWatcher`, `ExplorerPane` and `MainWindow` (#43), and
  the empty message the tests' `Gui.WaitUntil` posted (#58).
  ➕ wxWidgets raises nothing when the session goes on after another program refused to end it, so
  `SessionService` writes the session as Windows asks and keeps every window open. A shutdown refused
  elsewhere no longer closes Stilion. Checked on the published build with Windows' own messages.
- [x] The editor's name: `AccessibleName` keeps RichEdit's own accessible object now (#45), so the editor no
  longer needs `AccessibleNamer`. The explorer's rename field still does (wxWidgets#27580); keep only
  what it uses.
  ➕ `AccessibleNamer` is one method now, and the editor keeps it: `AccessibleName` tells screen readers of
  each new name, which it should, and JAWS and NVDA say the new name of the control that has the focus.
  They would say the file's name once more as a file opens in the blank tab or is saved under a new name.
  Nothing to post upstream.
- [x] Keep what still waits: the end-of-text recoloring (wxkit#42), `TomDocument.Replace`
  (wxWidgets#27571), the subclassing by `UiaProviderBlocker` and `SidewaysScroller` (wxkit#52), the
  chord's no-break space (wxWidgets#27578), `EditorTabs.CloseKeepingFocus` (#27579), `SettingsDialog`'s
  Ctrl+Tab (#27581), `Viewport`'s fallback (#27500). Check each issue's state again first.
  ➕ All open on 2026-12-22. WxKit carries another fix for the notebook (wxWidgets#27557), and closing a tab
  from outside no longer needs `EditorTabs`' hiding of the notebook. Closing every tab from an editor still
  does: the focus would pass through each editor in turn, and a new test shows it.
- [x] A removal that changes what a screen reader hears, loses an editing guarantee
  (`ColoringLeavesEditingAloneTests`) or makes coloring slower is undone, and the finding goes upstream.
  ➕ What was undone is above; none of it is a defect of WxKit's or wxWidgets', so nothing was posted.
- [x] CLAUDE.md: the pinned version. CLAUDE.md and `docs/architecture/`: every rule that described a
  workaround now gone. Use the new
  member names in this plan and the later ones as they are carried out.
- [x] tests: the canary tests that waited for a fix become plain tests of the new behavior; the silence
  tests pass with JAWS running
- [x] validation commands pass, including `./scripts/Test-Publish.ps1`, and
  `./scripts/Measure-Performance.ps1` shows coloring and startup no slower
  ➕ The old and the new build measured in turn, JAWS running, the processor 8 to 26% busy: a file opens
  colored in the same time (72 and 71 ms on average over the four languages), a key typed is colored in
  4.5 ms at the median in both, under 12 ms at the 95th percentile. An empty session starts in 238 and
  245 ms, one of eight tabs in 545 and 551 ms, against differences of 15 ms and more from run to run: about
  half of it is `FontEnumerator`, which lists every installed font the first time it's asked for one.
  `SetDefaultTabInterval` lays out the lines in view each time, about 0.5 ms more than setting it with the
  document frozen, so `EditorPage` sets it only when the tab width changes or other text is put in.

### Task 2: Search for trademarks on the name (gate)

Outcome: the app is renamed to **Stilion** (the user's decision, 2026-12-23). For Punctum, PUNQTUM is
registered in class 9 in the US (for software among other goods) and in Israel, PUNCTUA is applied for in
the US in classes 9 and 42, and a German software company is named punctum. For Stilion, no identical mark
was found in the American, Israeli or EU registers; national French and German marks, TMview, WIPO and the
UK IPO are not searched. Everything is in `docs/release/trademark-search.md`.

#### Files
- Create: `docs/release/trademark-search.md`

#### Steps
- [x] Search the public registers for "Punctum" and close variants in Nice classes 9 (software) and 42
  (software services): the USPTO's trademark search, EUIPO's eSearch plus and TMview, WIPO's Global
  Brand Database, and the UK IPO; in France, INPI's register, and in Israel, the Israel Patent Office's
  (with the US, the key markets); and search for software products and companies already using the name
  (app stores, GitHub, package registries, the web). In Israel, search the Hebrew spelling (פונקטום) too.
  A register that can't be searched from here is recorded as not searched, with its address, for the
  user to search by hand; TMview standing in for it is said so.
- [x] Record each search: where, when, the query, and every hit with its owner, classes, status and
  whether it could conflict, in plain words. This is a record for the user, not legal advice; say so at
  the top.
- [x] If anything could conflict, mark this task ⚠️ and stop: keeping the name, asking a lawyer, or
  renaming is the user's decision (the master plan lists the names already dropped). Decided on 2026-12-23:
  renamed to Stilion, with `stilion` as its only command.
- [x] validation commands pass (documentation only)

### Task 3: Get the repository ready to go public

#### Files
- Modify: `docs/plans/**`, `CLAUDE.md`, `README.md`, anything else the search finds

#### Steps
- [x] Find every mention of private repositories, private tools and local paths in committed files, and
  replace each with a public reference or a plain description. Ondine is public now, so its mentions
  stay. A search on 2026-12-22 for the name of every private Oire repository found none, in the files or
  in any commit; run it again, since this phase adds files, with the list from
  `gh repo list Oire --visibility private` (never written into a committed file).
  ➕ Run again on 2026-12-23: none, in the files, in any commit or in what GitHub keeps beside them (the
  pull requests' own commits and texts, and the CI logs), which goes public too.
- [x] What that search did find: `docs/plans/completed/001-coloring-spike.md`'s post-completion said that
  Ondine is private; and the example path in `RecentMenu`'s doc comment, `RecentHistoryTests`,
  `SettingsServiceTests` and plan 002 looked like a real folder, so it's `C:\projects` now.
  ➕ Also changed: an example address in plan 007 no longer carries a real first name, the master plan says
  where `plan-exec` comes from, and what `docs/release/trademark-search.md` says of Stilion is facts alone.
  ➕ Commits before 2026-12-23 keep two local folder paths, of the Ondine and WxKit checkouts, with no user
  name in them; only rewriting the history would remove them.
- [x] Search every commit for secrets (keys, tokens, passwords), since going public shows the history too.
  ➕ None found, by patterns checked on planted samples; no scanner such as gitleaks was run.
- [x] Check that GitHub shows Oire's organization-wide security policy, contributing guide and code of
  conduct for the repository; the README links to them rather than to files of its own.
- [x] README: a first paragraph for strangers (what Stilion is, for whom, a short feature list), how to
  install (from v1; until then, building it), how to build, how to contribute, the license.
- [x] validation commands pass
- [x] With Task 2 clear and this task done, tell the user plainly that the repository can become public,
  with anything still against it. Making it public is the user's step.

### Task 4: Add the bottom pane

#### Files
- Create: `src/Stilion/Ui/Panes/BottomPane.cs`
- Modify: `src/Stilion/Ui/MainWindow.cs`, `src/Stilion/Ui/PaneNavigator.cs`, `CommandCatalog.cs`,
  the session state (`src/Stilion/Services/Session/WindowState.cs`: its visibility and height)
- Create: `tests/Stilion.Tests/Ui/Panes/BottomPaneTests.cs`
- ➕ The real paths, for every later task too: `src/Stilion/Ui/Commands/CommandCatalog.cs` only holds the
  commands; a new one is an id in `src/Stilion/Ui/Commands/CommandId.cs` and an `AppCommand` in
  `MainWindow.AddCommands`. `WindowState` is filled by `MainWindow.CaptureState`, put back by
  `MainWindow.RestoreAsync` and checked by `SessionService.Normalize`. The panes F6 goes through are the
  `NavigatedPane` list `MainWindow` gives `PaneNavigator`; the bottom pane comes after the editor.

#### Steps
- [x] `BottomPane`: a `Notebook` in a splitter under the editor tabs, hidden by default, its pages added
  by their owners (Notifications in Task 5; Search in Phase 3; Problems and References in Phase 4). Its
  visibility, height and current page are kept in the session.
  ➕ The splitter is a `src/Stilion/Ui/PaneSplitter.cs` (`MainWindow.PanelSplitter`), as the side bar's is, inside the side
  bar's. An owner gives `BottomPane.Add` a `BottomPanePage`: the name the session keeps, the tab's label,
  the page's window and what gives its first control the focus, before the session is restored. With no
  page (which Task 5 made impossible), View, Panel said "The panel is empty." and left the pane hidden and
  the focus where it was, whatever the session said.
- [x] `PaneNavigator`: F6 and Shift+F6 include the bottom pane while it's shown, landing on the current
  page's first control; Escape in it returns to the editor. View, Panel (Ctrl+J, as VS Code) toggles
  it; the sash has keyboard equivalents beside Phase 1's Wider and Narrower Side Bar (Ctrl+K Right
  and Ctrl+K Left): View, Taller Panel (Ctrl+K Up) and Shorter Panel (Ctrl+K Down), the user's choice,
  2026-12-20. The arrow says where the sash goes, as for the side bar: the panel's sash is at its top,
  so Up makes it taller. They're chords through `ChordHandler`, as Ctrl+K Left is (Ctrl+Alt with an
  arrow is refused).
  ➕ Ctrl+J hides the shown panel wherever the focus is, as VS Code's does, where Ctrl+Shift+E first goes
  to a shown explorer. It says "The panel is hidden." and moves the focus only if it was in the panel.
- [x] tests: hidden at first; F6 order with it shown; Escape; toggling it while it has the focus moves
  the focus to the editor; Ctrl+K Up and Ctrl+K Down change the height, each in its direction; the
  session keeps it
- [x] validation commands pass
  ➕ The hidden panel's two windows add about 3 ms to an empty session's start (medians of 191 and 199 ms
  over 45 starts of each build in turn, JAWS running). A page's controls add more: Task 5 measures again.
- [x] ➕ Found in this task, and older than it: a command that can't be done said nothing when its menu
  shortcut was pressed, such as Ctrl+Z with nothing to undo or Ctrl+Shift+E with no folder open. Windows
  says that a shortcut's menu opens, `MenuBuilder` disabled the item then, and Windows dropped the command.
  The items are now disabled only while a menu is really open. A test presses every shortcut of every
  command that says why it can't be done, extra shortcuts such as Ctrl+Shift+Z included, and tests that
  look at an open menu open it for real.

### Task 5: Add notifications

#### Files
- Create: `src/Stilion/Notifications/NotificationCenter.cs`, `Notification.cs`, `NotificationAction.cs`,
  `NotificationSeverity.cs`, `src/Stilion/Ui/Panes/NotificationsPane.cs`
- Modify: `src/Stilion/Ui/MainWindow.cs` (the page, the status bar's field), `src/Stilion/Ui/StatusBarField.cs`,
  `CommandCatalog.cs`, `src/Stilion/Documents/AutoSaver.cs` (its failure)
- Create, for Windows notifications: `src/Stilion/Notifications/IToastPresenter.cs`, `ToastPresenter.cs`,
  `ToastShortcut.cs`, `src/Stilion/Services/Configuration/NotificationSettings.cs`; modify
  `src/Stilion/Services/Configuration/AppSettings.cs`, `src/Stilion/Services/SettingsJsonContext.cs`,
  `src/Stilion/Ui/SettingsPages/GeneralSettingsPage.cs`, `src/Stilion/Utils/Constants/App.cs`
  (`AppUserModelId`, the shortcut's path)
- ➕ Also modify, for the new settings section: `src/Stilion/Services/Configuration/SettingsSection.cs` and
  `src/Stilion/Services/SettingsService.cs` (`Normalize` and `ChangedSections`). A new `StatusBarField`
  needs its width in `MainWindow.FieldWidths`.
- Create: `tests/Stilion.Tests/Notifications/NotificationCenterTests.cs`,
  `tests/Stilion.Tests/Notifications/ToastTests.cs`,
  `tests/Stilion.Tests/Ui/Panes/NotificationsPaneTests.cs`

#### Steps
- [x] `NotificationCenter`, one for the app: `Post(Notification)`, `Dismiss`, `Changed`. A `Notification`
  has a short sentence, a severity (information, warning, error), the time, its actions (each a label
  with a mnemonic and what it does) and, when it concerns one window (a language server, a connection),
  that window; it shows only there. A notification posted with the key of an earlier one replaces it
  ("Reconnecting to Ubuntu" by "Reconnected to Ubuntu"), so retries never pile up. Running an action may
  dismiss its notification, as the action says.
  ➕ The center sees a window as an `INotificationWindow`, which `MainWindow` is. An action that dismisses does
  so just before it runs.
- [x] Posting announces the sentence once through `IAnnouncer`, and changes the status bar's
  notifications field ("2 notifications", empty with none) silently; it never opens the pane nor moves
  the focus or the selection.
  ➕ With the focus in the list, a notification that replaces the selected one, or the first in an empty list,
  isn't announced: the list selects it, and the screen reader reads it there, so it would be heard twice.
  ➕ The status bar's empty Connection and Problems fields are 10 wide until Phases 5 and 4 fill them, to leave
  room for messages (`MainWindow.FieldWidths` says the widths they need).
- [x] `NotificationsPane`, a page of the bottom pane: a list labeled "Notifications" (also
  `AccessibleName`), newest first, each item its sentence and time; under it, a button for each of
  the selected notification's actions, then Dismiss and Clear All, each with a mnemonic. Enter in the
  list runs the first action, Delete dismisses, and the list's context menu (Shift+F10, the Applications
  key, a right click) holds the same commands. View, Notifications (Ctrl+K N, the user's choice,
  2026-12-20; a chord through `ChordHandler`, like Save All's Ctrl+K S) shows the bottom pane on this
  page with the newest notification selected. ➕ That is `BottomPane.Select`, `PanelSplitter.ShowPane` and
  `NotificationsPane.ShowNotification`. On the View menu, "N&otifications": N, I, T and S are taken.
  ➕ The page's controls are made as it first shows (`BottomPanePage.Build`), which keeps the start fast. An
  item gives the date too once its notification isn't today's. An empty list says "There are no
  notifications.", and Enter on one with no action "This notification has no action." After the
  Dismiss button, the list has the focus. "The panel is empty." is gone: this page is always there.
- [x] Auto save's failure (Phase 1: said once, on the status bar and through the announcer) also posts a
  notification, so it can be read again later; it's announced once, not twice.
  ➕ It goes by itself once the file is saved, or its tab closes, since what it says is no longer so.
- [x] Windows notifications: while no Stilion window is active, `Post` shows a toast with the same
  sentence through WxKit's `NotificationMessage` instead of announcing it, never both, since JAWS and NVDA
  read toasts themselves; the pane and the status bar's count change as always. Activating the toast
  brings the notification's window forward on the Notifications page, with it selected. If Windows can't
  show it, the sentence is announced. Auto save's failure as the focus leaves Stilion is the case to
  check by ear.
  ➕ "Active" means that the foreground window is one of Stilion's, dialogs included. Activated while a modal
  dialog is open, the toast brings Stilion forward and leaves the dialog the focus.
- [x] Settings, General gains a check box, "Show &Windows notifications when Stilion isn't active"
  (`notifications.toasts`, on by default; another mnemonic if W is taken). When it's off, the sentence
  is announced as before.
- [x] `ToastPresenter` and `ToastShortcut` follow Ondine's: `NotificationMessage.MswUseToasts` once at
  startup, with the absolute path of the Start menu shortcut the installer made (Task 9) and
  `App.AppUserModelId`. wxWidgets creates a missing shortcut, pointing at the running exe, so a copy
  with no installed shortcut, a check run, a test and an `--instance` run never call it, and announce.
  ➕ Left to check once the installer exists (Task 9), since only a real toast proves it: Windows shows it
  under Stilion's name; JAWS and NVDA read it once, and how, the toast's title being "Stilion", which Windows may
  say before it too; activating it brings Stilion to the foreground on the page; no second shortcut is made in
  the Start menu; and startup with it is as fast.
  ➕ The update trial of 2026-12-23 showed none: wxWidgets refuses the shortcut Inno Setup makes, so the installed Stilion
  announced instead (wxWidgets/wxWidgets#27619). `ToastPresenter.Create` now gives wxWidgets a shortcut of its own. A real
  one is still to be seen. `MswUseToasts` took about 50 ms in a program of its own, for loading Windows' part, and only the
  installed copy calls it, which `Measure-Performance.ps1` doesn't start.
- [x] Notifications aren't kept in the session.
- [x] tests: posting announces once and changes the count; replacing by key; a window's notification
  shows only in that window; the pane's MSAA names and roles in order; the buttons follow the selection;
  Enter runs the first action; Delete dismisses; Ctrl+K N shows the page with the newest selected;
  posting never moves the focus (the editor keeps it, and
  so does the list); auto save's failure announced once; with no window active, a toast and no
  announcement (a fake presenter), the announcement alone with the setting off or when the toast fails;
  activating the toast shows the notification; the check box's MSAA name
- [x] validation commands pass
  ➕ Startup is still to be measured against the build before this task (commit fc2933c), once, at the end of
  the plan, since it opens windows on the screen: the page adds a panel, a tab and a status bar field to every
  window, its controls only as it first shows. The figures taken on 2026-12-23 say nothing: the machine was up to
  49% busy, and both builds missed the budget.

### Task 6: Set up the translation catalogs

#### Files
- Create: the template and `Check-Catalogs.ps1`, where the chosen layout puts them (➕ WxKit's:
  `src/Stilion/po/Stilion.pot`, `scripts/Check-Catalogs.ps1`), and
  `src/Stilion.Engine/Utils/EngineText.cs` if the Engine has strings the user sees (➕ it has none)
- Modify: `src/Stilion/Stilion.csproj`, `.github/workflows/dotnet.yml` (the gettext step), `.gitignore`
  (`.mo` files), `src/Stilion/Utils/InterfaceLanguages.cs` (the layout direction)
- Create: `tests/Stilion.Tests/Localization/TranslationCatalogTests.cs`, `MnemonicTests.cs`

#### Steps
- [x] ➕ (Task 1a moves WxKit on: check these against the version pinned by then. Preview 7 has the same
  targets.) WxKit 0.2.0-preview.5's own defaults differ from Ondine's layout: catalogs as `po/<language>.po`
  with no `WxKitCatalog` items, the template as `po/<domain>.pot` (`WxKitTranslationTemplate` moves
  it), `-t:WxKitUpdateCatalogs` to merge it into the catalogs, and a catalog check of its own
  (`WxKitCheckCatalogs`) at build time. CLAUDE.md already says `po/`. Pick one layout first, and keep
  CLAUDE.md, this plan and the validation commands in step with it.
  ➕ WxKit's own layout, `src/Stilion/po`: no `WxKitCatalog` items and no list of languages to keep in step.
  Its check at build time looks at mnemonics and shortcuts only, so fuzzy and empty entries and a stale
  template are refused by a small script around gettext's `msgcmp`.
- [x] Extract the template as Ondine does (`dotnet build -t:WxKitExtract`), and check that every string
  the user sees is in it: search the code for string literals shown to the user outside `_()` (message
  boxes, labels, announcements, status bar text, dialog titles) and fix what's found. Engine strings the
  user sees, if any, go through an `EngineText._` of the Engine's own, as Ondine's `EngineText` does:
  the extractor finds it, `Program` hands it WxKit's lookup at startup, and it returns English until
  then and in tests.
  ➕ Every string was marked but .NET's own messages, always in English, in four failures (importing a theme
  or a language, removing one, creating a folder to open): `FailureMessages.Reason` says why instead. The
  Engine's messages only reach the log. The names of the keys in shortcuts (Ctrl, Shift, Delete) stayed
  English in every language, as in Ondine, until Task 7.
- [x] CI installs gettext as Ondine's workflow does (pinned release, SHA-256 checked) so the build
  compiles and embeds the catalogs with `msgfmt`; it fails if the committed template is out of date with
  the code. README's "What you need" gains msgfmt, as CLAUDE.md says.
  ➕ The template's references to lines of the code aren't compared, or every moved line would make it stale.
- [x] WXKIT1001 to WXKIT1005 (accelerators and shortcuts lost or added in a translation) stay errors,
  through `MSBuildTreatWarningsAsErrors`.
- [x] `Check-Catalogs.ps1` (or WxKit's check): rejects fuzzy entries, which WxKit silently leaves out of
  the build, and empty translations in every catalog, as Ondine's does. `TranslationCatalogTests` checks
  each catalog loads and is complete; `MnemonicTests` checks mnemonics are unique per menu level and per
  window and tab in every language (every menu built from `CommandCatalog`, every dialog, the explorer's
  and the editor's context menus), wxWidgets' stock buttons and entries wxWidgets' own catalog
  translates included, as Ondine's does.
  ➕ An entry left untranslated stays English: `Translations.Domain` keeps wxWidgets' catalog to wxWidgets' own
  text, such as Apply's label, which is checked with the rest. The questions' buttons are checked too, and
  every label with a mnemonic must be somewhere in what's checked. English had no letter taken twice.
- [x] `InterfaceLanguages.Apply` sets `Application.LayoutDirection` from the language, after the catalogs
  and before any window, as Ondine's `InterfaceLanguage.Apply` does; the editor (`EditorPage`'s text
  control) and the fields that hold code, paths, globs or shortcuts set left to right for themselves.
  ➕ Phase 1 already sets it in `InterfaceLanguages.Apply`, in this order, with no test of it: what's left
  is that test, and the editor and the fields.
  ➕ An edit control takes its direction as it's made: set afterwards, the text stays at the right edge, and
  RichEdit doesn't change at all. `TextDirection.MakeLeftToRight` makes the editor, Find and Replace's fields,
  Go to Line's, a new file's name and the exclude patterns; the explorer's rename field reads left to right too.
- [x] The settings' interface language lists English and every catalog's language, each in its own name
  ("Українська", "Русский", "Français", "עברית"). Phase 1 built it (`InterfaceLanguages`, the General
  page, "System" first): check it lists the new catalogs, rather than build it.
  ➕ Checked with a catalog put in `po` for the time of the check.
- [x] validation commands pass, including the catalog check

### Task 7: Translate the interface

#### Files
- Create: a catalog for each of `fr`, `de`, `ru`, `uk` and `he`, `src/Stilion/po/<code>.po`;
  `docs/glossaries/<code>.json` for each, `docs/glossaries/en.json` for the English itself, and
  `docs/glossaries/base.json` for what is never translated (Stilion, Oire, JAWS, NVDA), as Ondine's
- Create: `installer/Languages/` files come with Task 9

#### Steps
- [x] Write the English glossary first (`docs/glossaries/en.json`): the one word Stilion uses for each
  thing, and the words it avoids, for the interface, the documentation and later the manual. "Check"
  and "uncheck" for check boxes, never "tick" and "untick"; "screen reader"; "system tray";
  "notification" for Stilion's own and "Windows notification" for a toast; and so on. Then bring the
  interface's English strings in line with it, before anything is translated from them.
  ➕ Every placeholder has a comment for translators in the template. wxWidgets has no Hebrew catalog, but looks its
  own text up in Stilion's first: `StockLabels` marks what Stilion shows of it (OK, Cancel, Apply, the About box's
  title). What Windows writes, such as the file dialogs' buttons, stays in Windows' language. One catalog is checked
  without a build: `./scripts/Check-Catalogs.ps1 -Language <code>`, then
  `./scripts/Test-App.ps1 -Language <code> -NoBuild`.
- [x] Before translating, write each language's glossary (`docs/glossaries/<code>.json`): the fixed terms
  (editor, tab, pane, explorer, workspace, folder, search, match, notification, language server,
  completion, hot exit's wording, and the like), taken from VS Code's own translations
  (`github.com/microsoft/vscode-loc`), Notepad++'s and Ondine's catalogs, so Stilion says what users of
  other editors already know. The user reviews only where something clashes. The user's own choices come
  before any of these: "screen reader" is «программа экранного доступа» in Russian and «програма
  екранного доступу» in Ukrainian, "system tray" «системная панель» and «системна панель». Ondine's
  glossaries hold these and more of the user's choices, in their notes: carry over every shared term.
  ➕ The user's answers (2026-12-23) are in the glossaries as "The owner's choice": «Настройки», «область окна» and
  «Проводник Windows» in Russian, « Supprimer » for removing a language in French, and the names of keys below.
- [x] For each, create the catalog from the template, translated in full, in short plain sentences as
  the English is; keep placeholders and shortcuts; give every menu and window unique mnemonics; follow
  the glossary.
- [x] ➕ Keys have the names of each language's keyboards, in menus, messages and sentences alike (the user's
  decision, 2026-12-23): Strg, Umschalt and Entf in German, Maj and Suppr in French, the English names in Russian,
  Ukrainian and Hebrew. `KeyNames` has them all, from the catalogs, in wxWidgets' own context, so wxWidgets still
  reads each shortcut from its menu item.
- [x] Hebrew: check that the window, the panes, the tabs and every dialog are mirrored, the editor stays
  left to right, and the caret and selection in the editor behave as in English.
  ➕ Look at names that end or begin with punctuation in what is mirrored: `.gitignore` in the explorer's tree
  and the tabs, "C#" and "C++" in Change Language's list and filter.
  ➕ Controls that list names read left to right, with nothing added to the names; messages, menus, the title and
  the status bar have a LEFT-TO-RIGHT MARK (U+200E) where a name needs one, never spoken by Stilion itself.
- [x] Start the app in each language and check by ear with JAWS or NVDA that menus, dialogs and
  announcements read naturally; record anything awkward and fix it. This is the user's check, for the
  languages they read; Claude checks the rest with NVDA's speech viewer or a recording backend.
  ➕ Announcements were read through a recording backend in every language (`SpokenTextTests`). Listening to menus
  and dialogs (skipped: not automatable) is left to the user, and in Hebrew, whether JAWS says the mark in the
  title, the status bar, a message or a menu.
- [x] `docs/architecture/localization.md`: the catalogs, the glossaries, the right-to-left rule. CLAUDE.md,
  "Localization", keeps the rules for any string, gains the one that every task changing a string the
  user sees updates every catalog, and points to the file.
- [x] tests: `TranslationCatalogTests` and `MnemonicTests` pass for every catalog; in Hebrew, the main
  window's layout direction is right to left and the editor's left to right
  ➕ `MnemonicTests` has the side bar and the panel shown now, so the Notifications page's buttons are compared with
  the menu bar. `LabelFitTests` found the list of the settings' pages too narrow for its titles, in English too:
  its column fits them now.
- [x] validation commands pass, including the catalog check

### Task 8: Write the `bin` command

➕ `stilion` is the only command, with no short form (the user's decision, 2026-12-23).

#### Files
- Create: `installer/bin/stilion.cmd`, `installer/bin/stilion`
- Create: `tests/Stilion.Tests/Installer/BinCommandTests.cs`
- ➕ Modify: `.gitattributes`, `.editorconfig`, `.gitignore` (`bin/` ignored `installer/bin` too),
  `src/Stilion/StartupOptions.cs`

#### Steps
- [x] `stilion.cmd`: starts `..\stilion.exe` (relative to the script) with every argument passed through
  untouched (`%*`), without waiting (it's a GUI program), from the caller's current folder, so relative
  paths resolve there; the exit code is 0 once handed over. It is the repository's first batch file, which
  cmd.exe can misread with LF endings: add `*.cmd text eol=crlf` to `.gitattributes` and change its comment,
  which says there are none.
  ➕ When the first argument is `--version`, both commands start `stilion.exe` attached to the terminal, wait
  for it and give back its exit code (Task 9). When `stilion.exe` is missing, both say so and exit with 1.
  ➕ A folder typed as `"C:\my folder\"` reaches any Windows program as `C:\my folder"`: `StartupOptions` gives
  it its backslash back. After it, a second argument is still read as part of the first, except from
  PowerShell 7, which quotes it correctly.
  ➕ What cmd.exe can't pass: `&`, `|`, `<`, `>` and `^` outside quotes, which are its own signs. PowerShell puts
  no quotes around a name without spaces, so `a&b.cs` needs quotes of its own there (`'"a&b.cs"'`), and it
  drops an empty argument. `call stilion` doubles a `^`, even in quotes. In a network folder without a drive
  letter, cmd.exe works from the Windows folder instead, so relative paths fail; Git Bash has none of these limits.
  ➕ A program that reads the batch file's output to its end, such as `$x = stilion .` in PowerShell, waited until
  Stilion exited: only the shell script lets go of the output. Task 9 has Stilion let go of it itself.
- [x] `stilion`: a POSIX shell script for Git Bash and MSYS2 that does the same with `"$@"`,
  turning arguments that are MSYS paths (`/c/repo/x.cs`) into Windows paths with `cygpath -w` when
  `cygpath` exists, and leaving everything else alone. LF line endings (`.gitattributes`).
  ➕ MSYS turns `/c/repo/x.cs` into a Windows path by itself, but not `/c/repo/x.cs:12`, and leaves Windows paths
  alone, so converting first never converts twice. `cygpath` gets the path without `:line:column`, whose colons it
  would turn into other characters. `//server/share` stays as typed, since Windows reads it.
- [x] tests: from a temporary folder, `stilion.cmd file.cs:12` hands `stilion.exe` (a test stub executable
  that records its arguments and current folder) the right arguments and folder; arguments with spaces
  and `&`; the shell script under Git Bash when it's installed (skipped quickly when not)
  ➕ Also from Windows PowerShell and PowerShell 7, and from a batch file that goes on after it. The stub is
  compiled as the tests run, by the compiler that comes with Windows' .NET Framework (`StubProgram`).
- [x] validation commands pass

### Task 9: Build the installer

#### Files
- Create: `installer/stilion.iss`, `installer/Build-Installer.ps1`, `installer/Test-Installer.ps1`,
  `installer/Languages/Custom.<code>.isl` (English and each Task 7 language), `installer/signing.example.json`,
  `installer/deploy.example.json`, `installer/README.md`
- Modify: `.gitignore` (`installer/signing.json`, `installer/deploy.json`, `keys/`, `installer/Output/`),
  `src/Stilion/StartupOptions.cs`, `src/Stilion/Utils/Constants/CommandLine.cs`

#### Steps
- [x] `stilion.iss`, from Ondine's: the Decisions' install folder, privileges (all users by default, the
  privileges dialog for the current user alone) and this phase's contents, with no .NET runtime and no
  `CodeDependencies.iss` (Native AOT); a Start menu shortcut carrying `App.AppUserModelId`, which Windows
  notifications need (Task 5; a test checks that the two match, as Ondine's `InstallerTests` does); the
  `PATH` task (on by default, the machine's or the user's `PATH` to match the install); an optional "Add
  'Open with Stilion' to File Explorer's menu" task for files and folders (off by default), removed on
  uninstall; the "Also remove my settings" choice on uninstall; the installer's languages (English and
  Task 7's, Hebrew right to left); Inno Setup's own accessibility kept (no custom pages without labels).
  Keep it ready for components: Phase 4 adds the language servers as components.
  ➕ The settings choice is a question at the end of uninstalling, as Ondine's, since Inno Setup's uninstaller has no
  page for a check box; No is the default, and a silent uninstall takes `/REMOVESETTINGS`. The code that edits
  `PATH` is in `installer/PathEntry.iss`; it keeps the value's registry type, and leaves a `PATH` alone that would
  pass Windows' 32,767 characters. Installed again with a task unchecked, what that task added goes. The menu command
  is also there for drives and for the inside of the open folder. The uninstaller stops while Stilion is running.
  Stilion had no icon of its own yet, so neither had the installer; both got one after this plan
  (`docs/architecture/icon.md`).
- [x] `Build-Installer.ps1`, from Ondine's: refuses a dirty tree unless `-AllowDirty`; publishes the app
  (`Test-Publish.ps1`); builds the installer with Inno Setup's `ISCC`; signs `stilion.exe`, the installer
  and the uninstaller when `installer/signing.json` exists. Later phases add their parts to it (ripgrep,
  the language servers, the agents).
  ➕ `installer/InnoSetup.psm1` finds and runs the compiler, whose warnings fail the build. Signing is written but not
  tried, since there is no `signing.json`. `Test-Publish.ps1` runs its smoke check on a hidden desktop now, through
  `scripts/DesktopRunner.cs`, which `Test-App.ps1` uses too.
- [x] `--version` (Phase 1 has none): add it to `StartupOptions` and `Utils/Constants/CommandLine.cs`,
  printing the version and exiting before `Program.Main` claims the single instance. ➕ `MainWindow.VersionOf`
  already reads the version GitVersion gave the build. `stilion.exe` is a GUI program (`WinExe`), which
  has no console of its own. ➕ The commands already wait for `--version` when it's their first argument, and
  hand over their output (Task 8). Tried with a small .NET 10 GUI program behind them: redirected to a file, a
  pipe or a variable, `Console.WriteLine` is enough. In a terminal it prints nothing, so when `GetFileType` of
  `GetStdHandle(STD_OUTPUT_HANDLE)` is 0, call `AttachConsole(ATTACH_PARENT_PROCESS)` and write to `CONOUT$`
  opened by name: `Console.Out` alone works from cmd.exe and PowerShell, but not from Git Bash in a console.
  Never attach when there is an output already: what is printed then goes to the terminal instead of the file.
  ➕ `Utils/StandardStreams`, and `Utils/AppVersion.Current` in place of `MainWindow.VersionOf`. Otherwise Stilion
  closes, as it starts, every output handle it was given, so that no caller waits for its exit. `AppCommandTests`
  check both with the app itself, in a terminal without a window (`PseudoConsole`) as well as redirected.
- [x] `Test-Installer.ps1`: installs the built installer silently into a temporary folder, for all users
  (it asks for administrator rights) and with `/CURRENTUSER`, checks the files and the `PATH` entry,
  runs the installed `stilion.exe --smoke`, runs `bin\stilion.cmd --version`, uninstalls, and checks that
  everything is gone but the user's settings.
  ➕ It really installs on the computer, so it runs only when its user agrees. It works in four
  parts (`-Part`): the `PATH` code on registry keys made for the test, an install for this user, one for every user,
  and "Remove your settings too?" with a second installer built for folders of the test's own (`SettingsFolder` in
  `stilion.iss`), so the user's can't be reached. It saves both `PATH`s and the settings first and puts back what
  differs; `-Restore` does that after a run cut short. ➕ The one for every user goes into
  `Program Files\Stilion.InstallerTest`, which only administrators can change, since its uninstaller runs as one.
- [x] ➕ With Stilion installed, check Windows notifications, which no test shows (the list is under Task 5's
  `ToastPresenter` step). `App.ToastShortcutPath` is where the shortcut must be, `Oire\Stilion.lnk` in the Start
  menu's Programs folder.
- [x] `installer/README.md`: how to build and test the installer, what it needs (Inno Setup, the signing
  configuration, `keys/`), and how an installer is built (Task 11).
- [x] validation commands pass, including `./installer/Build-Installer.ps1 -AllowDirty` and
  `./installer/Test-Installer.ps1`

### Task 10: Update through NetSparkle

#### Files
- Create: `src/Stilion/Services/UpdateService.cs`, `src/Stilion/Services/IUpdateService.cs`,
  `src/Stilion/Services/UpdateInfo.cs`, `src/Stilion/Services/UpdateCheckResult.cs`,
  `src/Stilion/Ui/Dialogs/UpdateDialog.cs`, `src/Stilion/Services/Configuration/UpdateSettings.cs`
- Modify: `src/Stilion/Stilion.csproj`, `CommandCatalog.cs`, `src/Stilion/Utils/Constants/App.cs` (the
  appcast URL and the public key's place), `src/Stilion/Ui/SettingsPages/GeneralSettingsPage.cs`,
  `src/Stilion/Services/Configuration/AppSettings.cs` (the `updates` section),
  `src/Stilion/Services/SettingsJsonContext.cs`, ➕ `src/Stilion/Services/Configuration/SettingsSection.cs`,
  `src/Stilion/Services/SettingsService.cs` (`Normalize` and `ChangedSections`)
- Create, from SIC!'s: `src/Stilion/Services/LocalizedAppCastGenerator.cs`,
  `src/Stilion/Utils/ReleaseNotes.cs`
- Create: `tests/Stilion.Tests/Services/UpdateServiceTests.cs`,
  `tests/Stilion.Tests/Ui/Dialogs/UpdateDialogTests.cs`,
  `tests/Stilion.Tests/Services/LocalizedAppCastGeneratorTests.cs`,
  `tests/Stilion.Tests/Utils/ReleaseNotesTests.cs`
- ➕ Also create, in `src/Stilion`: `Services/UpdateCheckOutcome.cs`, `UpdateSource.cs`, `UpdateDownloader.cs`,
  `DownloadedUpdate.cs`, `UpdateScheduler.cs`, `IInstallerStarter.cs` and `InstallerStarter.cs`,
  `Utils/PrivateFolder.cs`, `Ui/UpdateController.cs` and `InstallOutcome.cs`; and `docs/architecture/updates.md`. Modify
  `installer/stilion.iss` (`/UPDATE`).

#### Steps
- [x] Add `NetSparkleUpdater.SparkleUpdater` at Ondine's version (3.1.0, or a later one if needed) and
  check it publishes under Native AOT with no warning. If it doesn't, mark this step ⚠️ and use only what
  Stilion needs of it (the appcast's format and Ed25519 verification, both small) in a class of its own,
  recording why; the rest of the task is the same.
  ➕ 3.1.0 publishes with no warning, and all of this task adds about 1.5 MB to `stilion.exe`, 31.1 MB now. Only its
  appcasts and signatures are used, not its `SparkleUpdater`: that one downloads a file of any size, and starts the
  installer from a script once the app has closed, so a refusal of Windows' question would leave the user without
  Stilion.
- [x] `UpdateService`, following Ondine's: checks the appcast (Help, Check for Updates; and once a day in
  the background when `updates.checkAutomatically` is on, the default), verifies the Ed25519 signature
  with the public key in `App` (Task 11 puts the real one there; until then the check refuses every
  appcast and logs why), compares versions, downloads the installer to a temporary folder and verifies
  it. A failure says so in one sentence on a manual check and only logs on a background one. Until v1
  nothing is at the appcast's URL, so that is what every check gives.
  ➕ Without a key it asks no server at all. The appcast's address is `https://stilion.oire.dev/appcast.xml`, after
  Ondine's and SIC!'s. The installer goes into a folder of the user's own under `%LOCALAPPDATA%\Oire\Stilion\updates`
  rather than the temporary folder, which a computer may have in a place its users share, and is held open until it
  runs.
- [x] Release notes in the interface language: `LocalizedAppCastGenerator` takes the item's `<oire:notes>`
  in the exact language, then the primary one (`de` for `de-AT`), otherwise the English
  `<description>`; a problem with the notes is logged and never stops the check. `ReleaseNotes` makes
  them plain text. ➕ They are Markdown alone: a tag in them is text, such as `stilion <folder>`. The notes' XML namespace is Stilion's own, the same constant in
  `installer/AppcastNotes.psm1` (Task 11). ➕ It is `LocalizedAppCastGenerator.NotesNamespace`.
- [x] A background check that finds a new version posts a notification, "Stilion X.Y.Z is available.",
  with Install, which opens `UpdateDialog`, and Skip This Version; one that finds nothing says nothing.
  A manual check opens `UpdateDialog` at once, or says "Stilion is up to date."
  ➕ If the user has gone to another program or a dialog by the time the server answers, a manual check posts the
  notification too, rather than take the focus. The window that asked last gets the answer.
  ➕ The next start after an update says in a notification whether it was installed, since the installer opens Stilion
  again either way and shows no message.
- [x] `UpdateDialog`: "Stilion X.Y.Z is available. You have A.B.C." with the release notes as plain
  text in a read-only text box (`EnableFocusFromKeyboard`), buttons Install, Remind Me Later and Skip
  This Version; Escape is Remind Me Later. Install downloads with a progress bar whose value the screen
  reader can read, then saves every window's session and backups (hot exit), starts the installer
  silently with a flag that restarts Stilion after it, and exits. For a per-machine install, Windows
  asks for administrator rights first; the dialog says so beside the Install button. ➕ Saving the
  session is `SessionService.Exit`, which says whether it was kept, and `ExitAllAsync` closes every
  window after it, or asks about unsaved tabs when it wasn't.
  ➕ `SessionService.WriteNow` comes before the installer starts, since after `Exit` nothing more is kept, and
  `ExitAllAsync` once the installer says that it's ready. The installer asks for administrator rights itself, waits for
  Stilion to close, and starts it again without those rights, updated or not. ➕ No installer was started: that Windows'
  question, a refusal of it, the wait and the restart work is Task 11's to check, once the user has agreed.
  ➕ While it downloads, Remind Me Later is Cancel Download. Enter in the notes is Install, the default button.
- [x] tests: a signed test appcast (a test key generated in the test) with a newer, the same and an
  older version; a bad signature refused; a failed download keeps the app running; the background
  check's notification and its actions; the notes in the exact language, in the primary one, in English
  without either, and with broken notes; Markdown as plain text; the dialog's MSAA names and
  Escape; the session saved before the installer starts (a fake starter)
- [x] validation commands pass, including `./scripts/Test-Publish.ps1`

### Task 11: Build signed installers by hand

#### Files
- Create: `CHANGELOG.md`, `installer/AppcastNotes.psm1` (from SIC!'s)
- Modify: `installer/Build-Installer.ps1` (`-Appcast` and `-Deploy`, from Ondine's),
  `src/Stilion/Utils/Constants/App.cs` (`UpdatePublicKey`), `installer/README.md`

#### Steps
- [x] Generate Stilion's key pair here, once, with NetSparkle's own command, as Ondine's and SIC!'s were:
  `dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator`, then
  `netsparkle-generate-appcast --generate-keys --key-path keys` (`keys/` is gitignored). Put the `.pub`
  file's contents into `App.UpdatePublicKey`. Tell the user to back up `keys/NetSparkle_Ed25519.priv`
  off the machine at once (losing it strands every installed copy), and, on another
  machine, to restore it into `keys/` rather than make a new pair. Never commit it, never send it
  anywhere. ➕ `UpdateServiceTests.TheAppHasAKeyToCheckUpdatesWith` is skipped until then; from then on every Stilion that
  isn't run apart really asks `App.AppcastUrl`, once a day.
  ➕ Made on 2026-12-23. Only the user's account can read `keys/`. **The backup is the user's to make.** Checked with a
  build whose appcast is on this computer: the app's tests, `--smoke` and `--instance` ask the server nothing.
- [x] `Build-Installer.ps1 -Appcast`, from Ondine's: after Authenticode signing (the Ed25519 signature
  covers the signed installer's bytes), writes `appcast.xml` and its signature to `installer/Output/`,
  with the English release notes from `changelogs/<X.Y.Z>.md` (a `<X.Y.Z.N>.md` first if there is one)
  and each translation from the folder of the same name beside it (`changelogs/<X.Y.Z>/<code>.md`),
  which `AppcastNotes.psm1` adds before signing the appcast again. A missing or empty one stops the
  build before anything is signed; `-NotesPath <folder>` takes them from elsewhere, for a trial. It
  refuses a key that isn't `App.UpdatePublicKey`, and an unsigned release without `-NoSign`. `-Deploy`
  implies `-Appcast` and uploads the installer, its signature and the appcast over SCP to the host in
  `installer/deploy.json`, for the appcast URL `App` names; nothing is deployed before v1. Later phases
  add their parts to the build (ripgrep in Phase 3, the language servers in Phase 4, the agents from
  CI's artifacts in Phase 5).
  ➕ The checks and the appcast are in `installer/Release.psm1`, which `AppcastScriptTests` run with keys of their own.
  `-KeyPath` names another folder for the key. `-Deploy` refuses `-AllowDirty` and `-NoPublish`. It has never
  connected to a server.
- [x] `CHANGELOG.md`: its `[Unreleased]` section, in plain sentences, for users, which each phase adds to.
  The release notes themselves, `changelogs/1.0.0.md` and its translations, are v1's (Phase 7).
- [x] `docs/architecture/releasing.md`, after Ondine's "Releasing": by hand, CI never builds a release;
  the key's backup; nothing distributed before v1; no `v1.0.0` tag, and why; the steps in Release, step
  by step, below.
- [x] Build an installer with `-Appcast` and trial notes, without `-Deploy`, install an older build with
  `Test-Installer.ps1`, and check that a locally served appcast offers the newer one, with the notes in
  the interface language, and updates to it.
  ➕ Stilion takes HTTPS addresses alone and has no option for another appcast, so the older build is made with
  `App.AppcastUrl` and `UpdateSource.IsAllowed` changed for this computer's server, with `-AllowDirty`, and the change
  is never committed. Check too what Task 10 couldn't: for all users, Windows' question refused (Stilion stays open and
  says so) and accepted; Stilion opened again without administrator rights, in the foreground, with its unsaved tabs; an
  update that can't be installed opening Stilion again; and the same for the current user alone.
  ➕ Unticked until the user has agreed to a run: it really installs on the computer. Both installers and the script that
  runs the trial and puts everything back are ready. Proved without starting an installer, with the published
  program on a hidden desktop: the update found by itself and by hand, its notes in French, the download, both
  signatures, an appcast and an installer signed with another key refused, and the session back afterwards. What only a
  real run shows: the installer waiting for Stilion, installing over it and opening it again. Windows' question can't be
  refused on a computer where UAC never asks.
- [x] Give the user the installer's full path, for daily use. From here on, an installer is built whenever
  the user wants one: `./installer/Build-Installer.ps1`, nothing tagged, released or uploaded.
- [x] validation commands pass

### Task 12: Update documentation

#### Steps
- [x] README: building and installing Stilion (no download before v1), updates, the `stilion`
  command, the interface languages, the bottom pane and notifications with their shortcuts;
  building the installer.
- [x] `docs/architecture/notifications.md`: what goes there, what stays a dialog, announced once, a toast
  instead while no window is active. `docs/architecture/releasing.md` (Task 11): the installer's
  layout too; ➕ updates have `docs/architecture/updates.md` (Task 10).
  `docs/architecture/localization.md` (Task 7): the English glossary. ➕ `notifications.md` has the bottom pane's pages
  too, for the phases that add theirs.
- [x] CLAUDE.md: each new file in "Where the details are", with when to read it (➕ `releasing.md` is there); and
  that Stilion never writes beside `stilion.exe`.
- [x] ➕ Change later phases where this one changed them: what they need to know of it is listed once, in Phase 3's plan,
  and each step that no longer fitted says so. Among them: a notification that changes silently needs its own way
  (Phase 5), and the program ssh asks for a password must answer before Stilion lets go of its output (Phase 6).
- [x] Tick Phase 2 in `docs/plans/000-master-plan.md`.
- [x] ➕ The app's tests can no longer cost the user what they had copied, which one stopped run had. `Test-App.ps1` runs
  them in a window station apart, which has its own clipboard; the two classes that need visible windows, and use no
  clipboard, stay beside the user's (`docs/architecture/testing.md`). That run had hung in a dialog wxWidgets shows by
  itself when another program has the clipboard open (trypsynth/wxkit#70), which the tests now prevent.
- [x] ➕ Say once, in Stilion's own words, that another program has the clipboard: Cut and Copy said nothing, Paste
  opened wxWidgets' technical dialog, and Copy Path opened it beside its own message. wxWidgets' errors go to
  Stilion's log (`docs/architecture/editor.md`, "The clipboard belongs to one program at a time").
- [x] ➕ Keep RichEdit loaded until the process ends: the tests, and the app's Debug build, crashed in `combase.dll` as
  they ended (wxWidgets/wxWidgets#27618). The published build didn't.
- [x] ➕ Type Enter and Tab once in the editor: the Ctrl+Tab switcher gave RichEdit the keys the page had handled.
- [x] validation commands pass, ➕ but for `./installer/Test-Installer.ps1` (Task 9)

## Technical details

### Installed layout

What this phase installs, and what later phases add:

```
Stilion\
  stilion.exe
  rg.exe                                        Phase 3
  agent\linux-x64\stilion-agent, rg             Phase 5
  agent\linux-arm64\stilion-agent, rg           Phase 5
  agent\linux-musl-x64\stilion-agent, rg        Phase 5
  servers\<language>\ (the server's files)      Phase 4
  servers\runtimes\node\, java\                 Phase 4
  bin\stilion.cmd, stilion
  manual\<language>\index.html, ...             Phase 7
  LICENSE, THIRD-PARTY-NOTICES.md
```

Downloaded later, per user (Phases 3 and 4): `%LOCALAPPDATA%\Oire\Stilion\tools\ripgrep\<version>\`,
`%LOCALAPPDATA%\Oire\Stilion\tools\servers\<language>\<version>\`.

### Release, step by step

First used for v1 (Phase 7). Before that, building the installer is all there is. By hand on the
maintainer's machine, as Ondine's CLAUDE.md says:

1. On `master`, every change merged: update the catalogs (every new string translated in all five, no
   fuzzy entries), write `changelogs/<X.Y.Z>.md` and its translations, `changelogs/<X.Y.Z>/<code>.md`,
   and move `CHANGELOG.md`'s `[Unreleased]` entries under the version; commit, so the tree is clean.
2. `./installer/Build-Installer.ps1 -Appcast` (try the installer), then `-Deploy`: it signs
   `stilion.exe`, the installer and its uninstaller, writes the appcast and its Ed25519 signature, and
   uploads them. The file names carry the version, `stilion-v1.0.0.250-setup.exe`.
3. Tag that commit with the same four-part version and push the tag:
   `git tag -s v1.0.0.250 -m "Release 1.0.0.250"`, then `git push origin v1.0.0.250`; add the version's link
   at the end of `CHANGELOG.md`.
4. Create the GitHub release from the tag with the installer from `installer/Output/`
   (`gh release create`, the notes from `changelogs/<X.Y.Z>.md`).
5. Open the next cycle on the next commit, never on the release commit: a three-part tag, "Start
   development of version X.Y.Z". After v1 that is `v1.0.1` or `v1.1.0`, never `v1.0.0` (Decisions).

## Post-completion

- **As soon as Task 11 makes it, by the user**: back up `keys/NetSparkle_Ed25519.priv` off the machine.
- **Manual check with JAWS and NVDA, by the user**: install, the privileges dialog, uninstall; an update
  from one build to a newer one through a locally served appcast, from the notification and from Help,
  Check for Updates; the Notifications page, and a Windows notification while another program is active,
  read once; the interface in the languages they read, Hebrew mirrored.
- The repository can go public as soon as Tasks 2 and 3 are done: Claude says so then, and when is the
  user's decision. The source being public isn't a release: there is still nothing to download.
- Phase 3's plan (`completed/004-navigation-and-search.md`) was written before this phase: it no longer builds the
  bottom pane, and its missing-ripgrep message becomes a notification. Check its names against what this
  phase built, and update it before it starts.
