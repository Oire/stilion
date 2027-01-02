# Phase 7: v1 release

## Overview

Phase 2 made Stilion installable and updatable, with installers built as 1.0.0.N and none distributed.
This is the first release anyone else gets. Phases 3 to 6 built
the rest of the editor. This phase ships v1: the user manual, in English and in every interface
language, a last pass over the translations, the release checklist run with JAWS and NVDA on the
installed build, and v1 released. It ends with the master plan's "Done when" checked and the master
plan moved to `completed/`.

The release work used to be one phase. It was split on 2026-12-20 (the user's decision): the trademark
search, the repository's readiness to go public, the catalogs and translations, the `bin` commands, the
installer, NetSparkle updates and releasing by hand moved to Phase 2 (`completed/003-first-release.md`), so
daily use could start early. This plan keeps what only makes sense at the end.

See `docs/plans/000-master-plan.md` for the binding decisions; its "Done when" is this phase's finish
line too.

**Written before Phases 2 to 6 landed.** This plan relies on what their plans (`003` to `007`, or their
copies in `completed/`) create: the installer and `./installer/Build-Installer.ps1` and
`./installer/Test-Installer.ps1`, `-Appcast` and `-Deploy`, `docs/architecture/releasing.md`, the
catalogs and glossaries (Phase 2); `./scripts/Measure-Performance.ps1`; `docs/language-servers.md`;
`CommandCatalog`. Before Task 1, check each against the code and update this plan where they differ
(mark the changes with "➕").

## Done when

- [ ] the user manual exists in English and in every interface language, opens from Help, User Manual
  (F1) in the interface language, and ships with the installer
- [ ] every catalog is complete for v1's strings, with no fuzzy or empty entries and unique mnemonics
- [ ] the release checklist has been run with JAWS and NVDA on the installed build, and the performance
  budgets hold in its measurements
- [ ] v1 (1.0.0.N) is released by hand, as `docs/architecture/releasing.md` says (Phase 2), and tagged
  with its four-part version
- [ ] the master plan's "Done when" is ticked, and the master plan is in `docs/plans/completed/`
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Stilion.slnx`
- test: `./scripts/Test-App.ps1`
- Engine and agent tests: `dotnet test --project tests/Stilion.Engine.Tests`
- format check: `dotnet format Stilion.slnx --verify-no-changes`
- catalogs: `./scripts/Check-Catalogs.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- installer: `./installer/Build-Installer.ps1 -AllowDirty`, then `./installer/Test-Installer.ps1`, ➕ which really
  installs on the computer, so only once its user has agreed
- measurements (not in CI, with JAWS running): `./scripts/Measure-Performance.ps1`

## Context

### Read first

- The conventions: `CLAUDE.md` (above all Versioning, Localization and Validation), and from
  `docs/architecture/`:
  - `localization.md`: before Tasks 1 to 3; `releasing.md`: before Tasks 1 (the installer), 4 and 5.
  - Every other file there: before Task 1, which describes to users what they say the app does.
  - `testing.md`: before writing any test in `tests/Stilion.Tests`.
- `docs/plans/completed/003-first-release.md` (the installer, updates and the release steps this
  phase uses).
- The `write-manual` skill, which writes the manual and translates it.

### Decisions already made (do not revisit)

- **The manual** is accessible HTML, written in English with the `write-manual` skill and translated into
  every interface language (the user's decision, 2026-12-20). It opens in the user's browser, never in
  Stilion's process (CLAUDE.md: no WebView2), in the interface language, falling back to English.
- **v1 is 1.0.0.N**, whatever the release commit builds as, and that commit gets its four-part tag, the
  repository's first. There is no `v1.0.0` tag: `next-version: 1.0.0` stands in for it, and the tag
  would start N again from 0, so installed copies would take v1 for an older version (Phase 2's
  Decisions).
- Everything in Phase 2's Decisions (the installer, updates, languages, notifications) holds.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths; interface
  changes add `AccessibilityInfo` checks and captured announcements.
- CLAUDE.md's rules apply throughout. Before each task, read in full the `docs/architecture/` files that
  "Read first" gives for it; a task that makes one of them wrong updates it in the same change.
- When scope changes, update this plan: new tasks get a "➕" prefix,
  blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Write the user manual

#### Files
- Create: `docs/manual/` (the manual's source and built HTML, a folder per language)
- Modify: `CommandCatalog.cs` (Help, User Manual), `installer/stilion.iss` and `Build-Installer.ps1`
  (ship it)

#### Steps
- [ ] Write the manual with the `write-manual` skill, in English: getting started, installing and
  updating, ➕ choosing which files Stilion opens (Settings, File Associations, and the installer's last page; what
  Windows asks, and what only its own settings change), the window and its panes, notifications, editing, files and
  encodings, Find and Replace, search, Quick Open and the command palette, IntelliSense and the language servers
  (bundled, downloaded, the user's own), WSL and SSH, the command line, settings, keyboard shortcuts (every command from
  `CommandCatalog`), troubleshooting (where the logs are, missing language servers, missing ripgrep). Accessible HTML:
  one `h1`, headings in order, tables with headers, no meaning in color alone.
- [ ] Translate it with the same skill into every interface language, following each language's glossary
  (`docs/glossaries/<code>.json`) so the manual names menus and commands exactly as the translated
  interface does; Hebrew right to left (`dir="rtl"`).
- [ ] Help, User Manual (F1) opens the shipped manual in the interface language (`manual\<code>\index.html`
  beside `stilion.exe`, English when there's none) in the default browser, or the online copy when it's
  not there. Never in-process: no WebView2 in Stilion's process (CLAUDE.md). Phase 1's `CommandCatalog`
  refuses F1 for every command (`HelpKey`), so this task lets Help, User Manual alone take it.
- [ ] ➕ The installer ships the manual: its files go into `[Files]` in `stilion.iss`, the list of installed files in
  `Test-Installer.ps1`, and `installer/README.md`.
- [ ] tests: F1 opens the right language's manual and falls back to English (a fake browser starter);
  F1 is refused for every other command
- [ ] validation commands pass

### Task 2: Keep the manual's shortcuts in step with the menus

#### Files
- Create: the shortcut table's generator and its test

#### Steps
- [ ] Generate the shortcut table from `CommandCatalog`, in every language (labels from the catalogs, ➕ keys through
  `KeyNames.Show`, so Strg+N in German), and
  a test that fails when a manual's table and the catalog disagree, so no manual can fall behind the
  menus.
- [ ] validation commands pass

### Task 3: Go over the translations for v1

#### Steps
- [ ] Every catalog is complete for v1's strings (the catalog check and `TranslationCatalogTests`), its
  mnemonics unique (`MnemonicTests`), its glossary followed; read through each for wording that drifted
  across phases, and fix it.
- [ ] Start the app in each language and check by ear with JAWS or NVDA that what Phases 3 to 6 added
  (the search pane, Quick Open, the palette, IntelliSense, problems, WSL and SSH, the dialogs) reads
  naturally; record anything awkward and fix it.
- [ ] validation commands pass

### Task 4: Write the release checklist and the changelog

#### Files
- Create: `docs/release/checklist.md`
- Create: `changelogs/1.0.0.md` and `changelogs/1.0.0/<code>.md` for each interface language
- Modify: `CHANGELOG.md`

#### Steps
- [ ] `checklist.md`: before a release (versions, the template up to date, catalogs complete, pinned
  tools and servers current or held back for a recorded reason, budgets measured), the manual check with
  JAWS and with NVDA on the installed build (gathered from every phase's post-completion check: the
  editor and coloring, tabs, explorer, Find and Replace, notifications, search, Quick Open, the palette,
  IntelliSense, problems, method navigation, a server downloaded on request, WSL, SSH, the `stilion`
  command, hot exit, updates, each translation's menus and Hebrew's layout, the manual in each language),
  Narrator for the editor and the dialogs, and tagging and publishing as `docs/architecture/releasing.md`
  says.
- [ ] `CHANGELOG.md`: v1's notes, in plain sentences, for users, from its `[Unreleased]` section; and the
  release notes the updater shows, `changelogs/1.0.0.md` and its translations.
- [ ] validation commands pass

### Task 5: Run the checklist and close v1

#### Files
- Modify: `docs/plans/000-master-plan.md` (then moved to `docs/plans/completed/`),
  `docs/release/checklist.md` (results), the measurements' document

#### Steps
- [ ] Run `./scripts/Measure-Performance.ps1` with JAWS running on the release candidate; every budget
  (window under 300 ms, keystroke under 16 ms on 5,000 lines, first search result under 200 ms on 10,000
  files) holds, or the miss is recorded and the user decides.
- [ ] The user runs the checklist with JAWS and NVDA on the installed build; a sighted person runs the
  master plan's scenario (open a local, a WSL and an SSH project, edit with coloring and completions,
  search, save, without help). Record both, with what each found and what was fixed.
- [ ] ➕ Before the release commit: README, "Installing" and "Updates" say that there is something to download, and
  where; `CHANGELOG.md`'s first lines and `installer/README.md` no longer say that nothing is released. Stilion and
  its installer have their icon (`docs/architecture/icon.md`), which the user can't see: ask whether sighted people
  who looked at it want anything changed before v1.
- [ ] Release v1 by hand, the first `-Deploy`, tag and GitHub release, as
  `docs/architecture/releasing.md` says (Phase 2), the key from `keys/` on the
  maintainer's machine.
- [ ] Tick the master plan's "Done when" items that hold, and Phase 7; then move the master plan to
  `docs/plans/completed/000-master-plan.md`, and update what points at it (CLAUDE.md, README,
  `docs/architecture/`, the plans).
- [ ] validation commands pass

## Post-completion

- If the repository isn't public yet, it goes public when the user decides (it could from Phase 2's
  Task 3 on); check that CI, the release steps and the README read right for strangers.
- Announce the release where the user chooses (screen reader communities, the Oire site).
- Report the findings recorded during v1 upstream if not done yet: to Vispero (JAWS), to wxWidgets and
  WxKit, to TextMateSharp.
