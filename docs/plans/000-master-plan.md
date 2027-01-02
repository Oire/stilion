# Stilion v1 roadmap

This is the master plan. `/planning:plan-exec` (from [github.com/Oire/debussy](https://github.com/Oire/debussy))
does not run it: each phase below has its own plan in `docs/plans/`, and each phase plan becomes its own
pull request. The plans for Phases 1 and 3 to 7 were written on 2026-12-12, before Phase 1 started, so each later plan names what the earlier ones
build: before a phase starts, check its plan against what the phases before it actually built, and
update it. When a phase lands, tick it here and adjust the phases after it if what we learned changes
them.

On 2026-12-20, after Phase 1, the release work was split so Stilion could be installed and used every
day early (the user's decision): Phase 2 makes it installable and updatable, and the final phase keeps
the manual, the checklist and v1 itself. The phases after Phase 1 moved one number later, and their
plan files with them; the completed plans (`completed/001` and `completed/002`) keep the old numbers,
as their notes say.

The app is called Stilion, after *stilus*, the Roman writing tool that wrote with one end and smoothed
the wax out with the other; a stylus also makes braille dots by hand. The word itself is coined. Its
only command is `stilion`, on Windows and on the remote side alike, with no short form. Plume, Tengwa,
Levitas, Ogma and Scriptum were considered and dropped for clashes with existing products or Tolkien's
estate, and Punctum, the first name, in Phase 2 (see below).

## Overview

A light, fast, accessible code editor for Windows: a VS Code replacement for everyone, designed with
screen reader users (JAWS, NVDA) in mind. We don't build a crutch for blind users; we build a good
editor that sighted and blind people both enjoy, so it has syntax coloring, a VS Code-like layout,
and VS Code themes, and every part of it works as well from the keyboard and with a screen reader.

v1 does five things:

1. edits several files at once, in tabs;
2. shows the project as a tree (Ctrl+Shift+E);
3. searches the whole project (Ctrl+Shift+F);
4. works on folders in WSL and over SSH;
5. gives IntelliSense through language servers: C#, PHP, C++, JavaScript and TypeScript, Kotlin,
   bundled; and for other languages (Rust, Go, Python, Ruby, Zig, D, Lua, Julia, Nim and more) a server
   downloaded on request or found with the language's own tools.

## Done when

- [ ] every phase below has landed
- [ ] a JAWS user and a sighted user can each open a local, WSL, and SSH project, edit with coloring
  and completions, search, and save, without help
- [ ] the performance budgets in "Testing" hold in the published build's measurements
- [ ] the app has an installer and updates, a manual, and its interface and manual in French, German,
  Russian, Ukrainian and Hebrew, and its name has passed a trademark search

## Phases

- [x] **Phase 0: coloring spike** (`completed/001-coloring-spike.md`, results and verdict in
  `docs/spikes/coloring.md`). The riskiest part first, before any UI:
  TextMateSharp working (under Native AOT if possible), coloring RichEdit through TOM fast enough on 5,000 lines, undo
  history and the modified flag left clean, and JAWS reading normally while coloring runs. Its
  verdict: Native AOT, TextMate, and RichEdit with its own UI Automation provider refused.
- [x] **Phase 1: local editor core** (`002-local-editor-core.md`). The Engine project and `LocalWorkspace`; main window, menus,
  status bar; tabs; explorer pane; the editor with encodings, line endings, `.editorconfig`,
  auto-indent, Go to Line, the Find and Replace dialog; coloring from Phase 0 with themes; settings
  dialog; announcements; hot exit and session restore; logging; the command line (open folders
  and files from a terminal, handed to the running instance). Built, and its performance budgets met
  on a quiet machine with JAWS running; the user's manual check with JAWS, NVDA and Narrator is in
  plan 002's Post-completion.
- [x] **Phase 2: first release** (`completed/003-first-release.md`). A trademark search for the name, the
  repository ready to go public, the bottom pane with notifications, the catalogs and the interface in
  French, German, Russian, Ukrainian and Hebrew (right to left), the `stilion` command, the installer
  (Inno Setup, as Ondine), NetSparkle updates, installers built by hand as 1.0.0.N and not distributed.
  Note: the app was called Punctum until 2026-12-23, when the user chose the new name, Stilion, and everything was
  renamed. The repository is now `github.com/Oire/stilion`. The completed plans keep the old name, as they do the old
  phase numbers.
  Done, and checked with an installed copy on 2026-12-23: the installer, a real update and a Windows notification.
  What is left to check by hand is in the plan's Post-completion.
- [x] **Phase 3: navigation and search** (`completed/004-navigation-and-search.md`). The search pane with ripgrep, Quick Open, the command
  palette; ripgrep in the installer, downloaded on request when missing, and pinned tools kept current
  by a weekly workflow. (Go to Symbol needs a language server and moves to Phase 4.) Built on 2026-12-24;
  its numbers are in `docs/measurements.md`. The check by ear is still to do: plan 004's Post-completion.
- [x] **File associations** (`010-file-associations.md`). Added on 2026-12-30 (the user's decision), a small pull request
  between Phase 3 and Phase 3a: a page in Settings to choose the files Stilion opens, offered as the installation ends.
  Built on 2027-01-02. The check by ear, and with a real installation, is still to do: plan 010's Post-completion.
- [ ] **Phase 3a: large files in parts** (`009-large-files.md`). Added on 2026-12-24 (the user's decision), to come before
  language servers; the later phases keep their numbers. A file over the part size stays on disk, and the editor
  shows and edits one part of it at a time, for SQL dumps of 500 MB and more.
- [ ] **Phase 4: language servers** (`005-language-servers.md`). The LSP client, completion, signature help, hover, go to
  definition, references, rename, diagnostics and the problems pane, semantic-token coloring, Go to
  Symbol, method navigation (F7, Shift+F7); the bundled servers in the installer, and the server
  catalog for other languages.
- [ ] **Phase 5: agent and WSL** (`006-agent-and-wsl.md`). The Agent project, the wire protocol, `RemoteWorkspace`, the
  bootstrap and upload, WSL distributions in the Connect dialog, reconnecting, the `stilion`
  command on the remote side.
- [ ] **Phase 6: SSH** (`007-ssh.md`). ssh.exe transport, `~/.ssh/config` hosts, `SSH_ASKPASS` prompts in an
  accessible dialog, the containerized sshd tests.
- [ ] **Phase 7: v1 release** (`008-release.md`). The user manual in every interface language, a last
  pass over the translations, the release checklist with JAWS and NVDA, v1.0.0, and this plan moved to
  `completed/`.

## Decisions already made (do not revisit)

### Stack and repository

- C# on .NET 10, WxKit for the UI (our own bindings; we change WxKit when the editor needs it),
  one executable. Native AOT is preferred, not required: if it fights us, the app publishes
  single-file as Ondine does. Phase 0 kept Native AOT: one 15.7 MB executable, against 46 MB
  single-file without it. Windows only for v1; the Engine and the Agent stay portable.
- Refractor (prism) speaks announcements, and only speaks when a screen reader is running. The app
  talks to an `IAnnouncer` interface, as Ondine does, so tests capture announcements and the
  backend can change. Ondine announces through WxKit's `LiveRegion` instead. Phase 1 made it the
  fallback when prism finds no screen reader (plan 002, Task 4): prism reaches Narrator only through
  a backend it never picks by itself, and Narrator hears the live region's UI Automation notification.
- Ondine's conventions apply: its CLAUDE.md rules, `.editorconfig`, pinned package versions,
  GitVersion, xunit.v3 with AwesomeAssertions, gettext through `_()`, settings in
  `%APPDATA%\Oire\Stilion`, Serilog, Apache 2.0.
- One repository, one version, for the app and the agent. Projects, a deliberate exception to the
  one-project rule because there are two executables for two operating systems:
  - **App**: Windows, WxKit UI.
  - **Agent**: console host over stdin and stdout for linux-x64, linux-arm64 and linux-musl-x64,
    Native AOT if it works, otherwise a self-contained single-file build. Linux AOT builds run on Linux CI runners, or in WSL during development.
  - **Engine**: shared by both: file system, ripgrep search, file watching, language-server
    processes.
  - **Tests**: `tests/Stilion.Tests` for the app (Windows, WxKit, WPF's UI Automation client), and
    `tests/Stilion.Engine.Tests` for the Engine and the Agent, plain `net10.0`, so they also run on a
    Linux runner (the user's decision, made while writing the phase plans).

### Release, updates and languages

- Inno Setup installer, for all users into Program Files by default, with "only for me" offered (the
  user's decision, 2026-12-20); updates through NetSparkle with Stilion's own Ed25519 key, driven by
  Stilion's own dialog. Releases are built by hand on the maintainer's machine, as Ondine's and SIC!'s
  are, and tagged with their four-part version. Nothing is distributed before v1 (the user's decision,
  2026-12-22): from Phase 2 on, installers are built as 1.0.0.N with no tag, GitHub release or upload,
  and v1 is one of them, 1.0.0.N, with no `v1.0.0` tag, which would start N again. The update key stays
  in the gitignored `keys/` there, backed up off the machine, never in CI. Stilion never writes beside
  `stilion.exe`: what it downloads later (ripgrep, language servers) goes to
  `%LOCALAPPDATA%\Oire\Stilion\tools\`, and only on the user's action.
- Every tool and server Stilion downloads or bundles is pinned, with its checksums, in one manifest
  (`tools.json`, Phase 3); a weekly workflow opens a pull request when a newer release comes out, so v1
  doesn't ship years-old tools.
- The interface, and later the manual, in French, German, Russian, Ukrainian and Hebrew at least,
  translated by Claude with the terms of VS Code's own translations and other editors; each phase
  translates its new strings as it adds them. Hebrew lays the window out right to left; the editor stays
  left to right.

### Architecture

- Everything the UI does to a project goes through `IWorkspace`. `LocalWorkspace` runs the Engine
  in the app; `RemoteWorkspace` talks to the Agent, which runs the same Engine.
- The wire is one stdin/stdout pipe with binary framing: channel number, length, payload. Channel 0
  is JSON-RPC 2.0 with System.Text.Json source generation; channels 1 and up are raw
  language-server bytes, which the agent passes through without parsing. Remote URIs keep their
  Linux paths, so nothing translates paths.
- A hand-written LSP client covers: initialize, didOpen, incremental didChange, didClose,
  completion, hover, signatureHelp, definition, references, publishDiagnostics, rename, semantic
  tokens, documentSymbol. Code actions come after v1.
- Search is ripgrep with `--json`: `rg.exe` ships in the installer, a static Linux build is uploaded
  with the agent.
- Agent install: the app runs a short bootstrap over `ssh -T host` or `wsl.exe -d Distro`, which
  checks `uname -sm`, looks for `~/.stilion/agent/<version>/agent`, uploads it with
  `cat > file && chmod +x` when missing, starts it, and the two sides compare versions.
- The remote `stilion` command is the agent binary itself, chosen by the name it's started as, as BusyBox
  does. The bootstrap points `~/.stilion/bin/stilion` at the current agent, and links it from `~/.local/bin`
  when that folder exists and holds no file of that name already; it never overwrites a file it didn't make
  and never edits shell startup files. Each running agent listens on a Unix socket in `~/.stilion/run/`
  (folder mode 0700, so only the same user can connect). `stilion` resolves its paths against the shell's
  current folder, sends them to any live agent's socket, and that agent passes them to the app over channel
  0; the app routes them as the Windows command does, among the windows connected to that machine, and a
  folder opens a new window connected to the same machine. With no live agent, `stilion` says Stilion isn't
  connected to this machine and exits 1. It works the same inside WSL and over SSH.
- SSH uses Windows OpenSSH (`ssh.exe`), so `~/.ssh/config`, keys, ssh-agent and jump hosts work as
  in the terminal. Password and host-key prompts come through `SSH_ASKPASS` into an accessible
  dialog.
- Language servers start lazily, on the first file of their language. Stilion ships every server it
  may redistribute, with its runtime when it needs one, so they work with nothing to install; the
  installer offers the large ones as checkboxes, checked by default (the user's decision, made while
  writing the phase plans). A command in Settings overrides the bundled server. On WSL and SSH the
  remote machine's servers run. A missing server is one notification with what to do. Other languages
  come from a server catalog (the user's decision, 2026-12-20): a server published as one archive is
  downloaded on request, checked against its SHA-256; a server that comes with its language's own tools
  is found on `PATH`, its install command offered; Stilion never runs a package manager for the user.
  A bundled server left out at install is downloaded the same way.

### Interface

- Menu bar: File, Edit, View, Go, Window, Help; every command is in a menu with its shortcut. Phase 1
  built the others from the `CommandCatalog`, which refuses what the house rules forbid (CLAUDE.md,
  "Accessibility is load-bearing", the commands and menus rule); Phase 3 creates the Go menu and moves
  Go to Line into it, since no menu holds a single item. Alt+F4 is File, Close Window; File, Exit has
  no shortcut; chords (Ctrl+K then a key) go through the catalog's `ChordHandler`. Native status bar:
  line and column, encoding, line endings, language, connection, problem count. The title shows `[WSL:
  x]` or `[SSH: x]`. One folder per window.
- Documents are tabs (`Notebook`). Focus stays in the editor; Ctrl+Tab announces the file name, in
  tab order or most-recently-used order (a setting); the Window menu lists open files; Ctrl+W
  closes. Native MDI is out: WxKit doesn't bind it and tabs serve everyone better.
- The editor is a `TextCtrl` with `MultiLine | Rich2`, the native RichEdit control, with its own UI
  Automation provider refused (Phase 0's verdict, after the JAWS and NVDA check). Encoding (UTF-8
  with or without BOM, UTF-16) and line endings are kept on save, except mixed line endings, which
  become LF, and the user is told; `.editorconfig` sets indentation; Enter auto-indents; Ctrl+G goes
  to a line. Word wrap can be turned on and off from the View menu. Every line number the user sees
  (status bar, Go to Line, diagnostics, search results) counts the file's lines, never wrapped
  display lines, which RichEdit's line messages count once text wraps. Undo and redo say what they
  changed, through the announcer, since RichEdit with its provider refused doesn't let screen
  readers read it. Find and Replace is a modeless dialog of Stilion's own, laid out as Notepad's,
  with Match case, Whole word and Regular expression, and F3 and Shift+F3. Files can save themselves
  after a delay or when the focus leaves the editor (off by default).
- Panes: explorer on the left, a bottom pane for notifications, search results, problems and
  references. F6 and Shift+F6 cycle through them, every pane can be hidden, Escape returns to the
  editor.
- Notifications (the user's idea, 2026-12-20, as VS Code's notification center): a page of the bottom
  pane for what the user may act on later (an update, a missing tool or server to download, a stopped
  server to restart, a lost connection to retry), each with its own action buttons. Posting one is
  announced once and counted on the status bar; it never opens the pane or moves the focus. A question
  that needs an answer now stays a dialog.
- Explorer (Ctrl+Shift+E, `TreeCtrl`): folders load on expand; Enter opens, F2 renames, Delete
  sends to the Recycle Bin locally, asking first unless the user turned that off (on by default),
  and always asks on a remote, which has no bin; the context menu has New File and New
  Folder; the watcher updates only changed items, never rebuilding the tree or moving focus;
  `.gitignore` and the exclude settings hide folders.
- Search pane (Ctrl+Shift+F), hidden by default: query, Match case, Whole word, Regular expression
  (ripgrep's syntax, beside the Find dialog's .NET syntax), include and exclude patterns. Results are a tree: files as roots with their counts, matches one
  level down. Results stream in batches, a new search cancels the running one, results stop at
  20,000, and the end is announced as "N results in M files". Enter, or F4 and Shift+F4, opens the
  match with it selected.
- Problems pane: F8 and Shift+F8 go to the next or previous problem and speak it; an optional sound
  plays when the caret lands on a line with an error or warning.
- Quick Open (Ctrl+P), Go to Symbol (Ctrl+Shift+O) and the command palette (Ctrl+Shift+P) are each
  a filter box and a list in a dialog.
- IntelliSense: the completion popup opens automatically by default (a setting). Focus stays in the
  editor; Up and Down move through items and, when a screen reader runs, speak each item and its
  kind. Sighted users get the VS Code-style popup with a documentation box and mouse support.
  Tab always accepts; Enter accepts only after you moved in the list (a setting). An automatically
  opened list signals with a sound, not speech (sound, speech or silent: a setting). Signature help
  is spoken on `(` and `,`. F12 goes to definition, Shift+F12 lists references in the results
  pane, F2 renames, Ctrl+K Ctrl+I opens hover documentation in a read-only text box.
- Method navigation: F7 and Shift+F7 move the caret to the next or previous function, method or
  constructor declaration and speak its name and kind, because C# and C++ have no keyword such
  as PHP's `function` to search for. It uses the language server's document symbols; with no
  server it falls back to the TextMate scopes, only for languages whose grammar tells a
  declaration from a call (Phase 0 records which). F9 stays free for breakpoints, as in VS Code.
- Connect dialog: hosts from `~/.ssh/config`, WSL distributions, recent folders.
- Command line, as `code` does: `stilion <folder>` opens the folder, or brings forward the window that
  already has it; `stilion <file>[:line[:column]]` opens the file in the window whose folder holds it, else
  in the last active window, at that line; with no arguments it starts as usual. A second start hands its
  arguments to the running instance through WxKit's `SingleInstance` and exits. Relative paths resolve
  against the caller's current folder. The installer (Phase 2) puts a `bin` folder on `PATH` with
  `stilion.cmd` and an extensionless shell script of the same name for Git Bash, as VS Code's `bin` folder
  does. Inside WSL and over SSH, the agent provides the same command (see Architecture, Phase 5).
- Settings (File → Settings, the interface language always included): completion trigger, Enter
  accepts, feedback mode, Ctrl+Tab order, font, theme, excludes, large-file limit, language-server
  commands, language-server trace.

### Syntax coloring (mandatory in v1)

- The base layer is TextMate grammars through TextMateSharp, with VS Code's grammars and themes, so
  it works with no language server running. LSP semantic tokens are an overlay when a server runs.
  Tree-sitter is the fallback if Phase 0 shows TextMateSharp can't work.
- The tokenizer keeps its state per line, re-tokenizes from the changed line until a line's state
  matches what it was, and colors only the visible lines plus a margin.
- Colors go on through RichEdit's TOM (`Freeze`, `Undo(tomSuspend)`), so they never enter the undo
  history, never mark the file changed, never move the selection, and never raise change events.
  Phase 0 called TOM through the COM source generator; from Phase 1, WxKit's `TextCtrl.SetStyles`
  does the same in WxKit's shim, and Stilion declares only the TOM it still
  needs (replacing a range without moving the selection) until WxKit
  offers it. TextMateSharp is at 3.0.2, matching with GregsEx, a managed regex engine.
- RichEdit's own UI Automation provider is refused on every editor (`UiaProviderBlocker`): with
  it, every color raised UI Automation text and value changes and cost 0.6 to 5 ms (Phase 0), so
  the "never raise change events" above holds only with it refused.
- The theme follows Windows: light, dark, or high contrast (high contrast uses system colors). Any
  theme can be chosen, and VS Code theme files can be imported.
- Edits are tracked with a shadow copy of the text: comparing from both ends gives the one range
  that changed, which feeds LSP incremental sync, re-coloring, and the modified flag.

### Error handling

- Never lose text, never move focus without saying so, announce once, Escape means No.
- Connection lost: the status bar and a notification with Retry Now say so, announced once; open files
  stay in memory and editable; Save says "Not connected, your changes are kept"; reconnect after 1, 2,
  5, 10, then every 30 seconds, plus a Reconnect command; files are checked against disk after
  reconnecting.
- A file changed on disk reloads quietly when its tab has no unsaved changes, keeping the caret
  line; with unsaved changes it asks.
- Saving writes a temporary file and renames it over the original; on Linux it keeps permissions and
  symlinks. Permission denied offers Save As.
- A crashed language server restarts up to 3 times in 3 minutes, then the status bar and a notification
  offer Restart.
- An agent of the wrong version is uploaded again; an agent crash is handled as a lost connection.
- Binary files (NUL bytes) ask first; files over 5 MB (a setting) open without coloring or a
  language server; text that isn't valid UTF-8 offers Reopen with Encoding.
- Hot exit: unsaved tabs are backed up every 30 seconds and restored with the session at the next
  start. Logs and the session go to `%LOCALAPPDATA%\Oire\Stilion`, which stays on the machine;
  Help → Open Log Folder. Settings and imported themes and grammars roam in
  `%APPDATA%\Oire\Stilion`; Help → Open Settings Folder (the user's decision, Phase 1).

### Testing

- Engine unit tests: change ranges, encoding and line-ending round trips, UTF-16 LSP positions with
  emoji, CRLF and tabs, framing and channels, ripgrep JSON.
- The agent is tested over stdin and stdout with no SSH; the real Linux agent runs on a Linux CI
  runner; SSH is tested against an sshd in a container. On the Linux runner, `stilion` is tested
  end to end: its paths reach the app's side of channel 0, and with no agent running it exits 1.
- A scripted fake language server tests the client; a nightly job smoke-tests the real servers.
- WxKit's accessibility checks (`AccessibilityInfo`) and captured announcements test what screen
  readers get; each release gets a manual JAWS and NVDA checklist.
- Performance budgets, measured on the published build by `./scripts/Measure-Performance.ps1` (not in
  CI: the numbers depend on the machine; Phase 0): the window appears in under 300 ms; a
  keystroke reaches a colored screen in under 16 ms on a 5,000-line file; the first search result
  arrives in under 200 ms in a 10,000-file project.

### Not in v1

Terminal, Git, debugger, extensions, split view, native MDI, code actions. Printing isn't planned at
all, so Ctrl+P stays Quick Open.
