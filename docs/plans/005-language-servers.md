# Phase 4: language servers

## Overview

This phase gives Stilion IntelliSense through language servers: completion, signature help, hover,
go to definition, references, rename, diagnostics with a problems pane, semantic-token coloring, Go to
Symbol, and method navigation (F7, Shift+F7). It's a hand-written LSP client for the subset the master
plan lists, talking to one server per language: C#, PHP, C and C++, JavaScript and TypeScript, and
Kotlin. Stilion ships these servers itself, with their runtimes, wherever their licenses allow, so they
work without installing anything; a server the user prefers can replace any of them in Settings. Code
actions come after v1.

Servers start through `IWorkspace`, so in Phase 5 a remote workspace starts them on the remote
machine and passes their bytes through a channel of its own, untouched; the client in the app doesn't
change. Everything the client says to the user goes through the announcer and short sentences, and
nothing it does in the background is heard.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding,
the Interface section's IntelliSense, method navigation and problems pane above all.

**Written before Phases 1 to 3 landed.** This plan names types their plans (`002-local-editor-core.md`,
`004-navigation-and-search.md`, or their copies in `completed/`) create: `IWorkspace`,
`LocalWorkspace`, `EditorPage` (with its `Edited` event and `TextChangeTracker`), `Document`,
`LineMap`, `CommandCatalog`, `EditorContextMenu`, `BottomPane`, `SearchPane`, `FilterListDialog`,
`IAnnouncer`, `CapturingAnnouncer`, `SettingsService`, `SettingsDialog`, `ColoringController`,
`ShownColorTracker`, `LineTokenizer`, `ThemeColors`, `ThemeCatalog`. Before Task 1, check each against
the code and update this plan where they differ (mark the changes with "➕"). ➕ Phase 2
(`completed/003-first-release.md`, added on 2026-12-20) built the bottom pane, notifications
(`NotificationCenter`) and the installer; Phase 3 built `tools.json`, `Update-Tools.ps1` and
`ToolDownloader`, which this plan uses for the servers. ➕ What Phase 2 left for later phases (the panel's pages,
strings and catalogs, letters, right to left, the tests' parts) is listed in Phase 3's plan
(`004-navigation-and-search.md`, or its copy in `completed/`) and holds here too.

➕ **What Phase 3 left for this one**, checked on 2026-12-24 (`docs/architecture/search.md` has the rules):

- The commands go on the Go menu (`CommandMenu.Go`), whose letters taken so far are F, G, N and P in English; D, G, N and
  V in German; F, G, P and S in French; Й, П, С and Ф in Russian; Й, Н, П and Ф in Ukrainian; ב, ל, מ and ק in Hebrew. The
  letters of the panel's pages and of the notifications' buttons count too.
- `FilterListDialog` is made to be derived from: its items are `FilterListItem`s, its texts `FilterListLabels`, and
  `isLeftToRight` is for names and code. Go to Symbol's items keep the document's order until something is typed; then the
  best match comes first, unless `FindMatches` is overridden, as in `LanguageDialog`.
- F4 and Shift+F4 are `SearchController.GoAsync`, over `SearchPane.FindMatch` and `SearchPane.Select`. Windows' tree tells
  screen readers of an item selected from code wherever the focus is, so `Select` highlights it and selects it only once
  the tree has the focus. The Problems and References pages need the same.
- `ToolDownloader` and the installer take what `tools.json` pins. `ToolDownloader` extracts `.zip` and `.tar.gz` archives.

## Done when

- [ ] Stilion bundles a server for every language it may redistribute one for (with its runtime when it
  needs one), recorded in `docs/language-servers.md`; opening a file of such a language starts its server
  once, on the first such file, with nothing to install; a server that can't be found says so once, with
  what to do; a crashed server restarts up to 3 times in 3
  minutes, then the status bar offers Restart
- [ ] ➕ the server catalog covers more languages than the five (Rust, Go, Python, Ruby, Zig, D, Lua,
  Julia, Nim and others Task 6 finds): a server Stilion may download is offered for download on the first
  file of its language and in Settings, and so is a bundled one left out at install; a server that comes
  with its language's own tools is found on `PATH`, its install command offered when it's missing
- [ ] ➕ the installer ships the bundled servers, the large ones as components checked by default
- [ ] the completion list opens as the user types (a setting), focus staying in the editor; Up and
  Down move through it and, with a screen reader running, speak each item and its kind; Tab accepts,
  Enter accepts only after moving in the list (a setting); an automatically opened list signals with a
  sound, speech or nothing (a setting); sighted users get a popup with a documentation box and mouse
  support
- [ ] signature help is spoken on `(` and `,`; Ctrl+K Ctrl+I opens hover documentation in a read-only
  text box; F12 goes to the definition; Shift+F12 lists references in the bottom pane; F2 renames
  across files in one undoable edit per file
- [ ] diagnostics fill the Problems pane and the status bar's count, are underlined in the editor
  without a sound or an event a screen reader announces, and F8 and Shift+F8 go to the next or previous
  problem and speak it; an optional sound plays when the caret lands on a line with an error or warning
- [ ] semantic tokens color over TextMate's colors in themes that enable semantic highlighting,
  silently and without breaking the keystroke budget
- [ ] Ctrl+Shift+O lists the file's symbols; F7 and Shift+F7 move to the next or previous function,
  method or constructor and speak its name and kind, with TextMate scopes as the fallback where Phase
  0 found them reliable
- [ ] a scripted fake language server tests the client in CI; a nightly job smoke-tests the real
  servers
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Stilion.slnx`
- test: `./scripts/Test-App.ps1`
- Engine tests: `dotnet test --project tests/Stilion.Engine.Tests`
- format check: `dotnet format Stilion.slnx --verify-no-changes`
- ➕ catalogs: `./scripts/Check-Catalogs.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- installer (it really installs on the computer, so only once its user has agreed): ➕
  `./installer/Build-Installer.ps1 -AllowDirty`, then `./installer/Test-Installer.ps1`
- measurements (not in CI, with JAWS running): `./scripts/Measure-Performance.ps1`
- bundled servers (from Task 6, once per machine): `./scripts/Get-LanguageServers.ps1`
- real servers (nightly, or by hand after fetching the servers, from Task 19):
  `dotnet test --project tests/Stilion.Tests -- --filter-trait "Category=RealLanguageServers"`

## Context

### Read first

- The conventions: `CLAUDE.md` (above all Layering, and the accessibility rules on focus and
  announcements), and from `docs/architecture/`:
  - `files-and-session.md`: before Task 1 (the workspace), Task 6 (the `tools` folder) and Task 15 (edits
    across files).
  - `editor.md`: before Task 3 (positions), Task 5 (changes) and every task that reads or moves the
    insertion point (Tasks 9 to 17).
  - `coloring.md`: before Task 8 (underlines) and Task 18 (semantic tokens).
  - `search.md`: before Task 6 (pinned tools), Task 14 and Task 16 (the filter-and-list dialog).
  - `notifications.md`: before Tasks 6 and 7; `releasing.md`: before Task 6 (the installer).
  - `localization.md`: before any task that adds a string the user sees.
  - `testing.md`: before writing any test in `tests/Stilion.Tests`.
- The Decisions of the Phase 1 and Phase 3 plans.
- The Language Server Protocol specification, 3.17 (`microsoft.github.io/language-server-protocol`):
  the base protocol (`Content-Length` headers), lifecycle, text synchronization, and the requests this
  phase implements. Positions are zero-based lines and UTF-16 code units by default, which is what .NET
  strings count.
- `docs/spikes/coloring.md`, "Function and method declaration scopes": which grammars tell a
  declaration's name from a call's (C++, PHP and JavaScript do; C# doesn't; Phase 1 added Kotlin's
  answer).

### Decisions already made (do not revisit)

- **The client is hand-written** (master plan): initialize, didOpen, incremental didChange, didClose,
  completion, hover, signatureHelp, definition, references, publishDiagnostics, rename, semantic
  tokens, documentSymbol. Plus what the lifecycle needs: initialized, shutdown, exit, didSave,
  `$/cancelRequest`, `completionItem/resolve`, and polite answers to the server's own requests
  (`workspace/configuration` with nulls, `client/registerCapability` accepted, `window/workDoneProgress/create`
  accepted, `window/showMessageRequest` answered with no choice, `window/showMessage` and
  `window/logMessage` logged, errors shown once in the status bar).
- ➕ **The client is Stilion's own, not a library** (asked on 2026-12-20). The .NET LSP libraries
  (OmniSharp's, and Microsoft's protocol types with StreamJsonRpc) are built around reflection and
  Newtonsoft.Json, which Native AOT doesn't take, and they cover far more than the subset above. The
  protocol types and the client (`Oire.Stilion.Lsp`) reference no WxKit, as the tokenizer doesn't, so
  they could become a library of their own later if another project wants them; until then they stay
  in the app (CLAUDE.md, "Layering": no projects for organization's sake).
- ➕ **Servers hear the interface language**: `initialize` sends `locale`, the interface language's tag
  ("ru", "fr"; "en" for English), so a server that has messages in that language uses them
  (TypeScript's diagnostics, for one). A new interface language applies at the next start, when the
  servers start again anyway.
- **JSON-RPC lives in the Engine**, under `Oire.Stilion.Engine.JsonRpc`, with framing kept apart from
  the endpoint: this phase's `Content-Length` framing for LSP, and Phase 5's channel framing for the
  agent's channel 0 reuse the same endpoint. Messages are serialized through `JsonTypeInfo<T>` from
  source-generated contexts (Native AOT). The LSP types and the client stay in the app
  (`Oire.Stilion.Lsp`): the agent passes language-server bytes through without parsing them.
- **Servers start through the workspace**: `IWorkspace.StartProcessAsync` gives a process's standard
  input, output and error as streams. `LocalWorkspace` starts a local process; Phase 5's
  `RemoteWorkspace` starts it on the remote machine and gives a channel's streams.
- **One server per language per window**, started lazily on the first document of its language, with a
  command per language from Settings. Large files (over the limit) never go to a server.
- **Positions** are converted through the document's `LineMap` (text lines at `\n`, UTF-16 columns);
  the client offers only `utf-16` as the position encoding. URIs come from the workspace
  (`IWorkspace.ToUri` and `FromUri`): `file:///C:/...` locally, the Linux path remotely.
- **Stilion ships every server it may redistribute** (the user's decision: ship the most we can). For
  each language, Task 6 picks a maintained server whose license allows bundling, and its runtime when it
  needs one, also redistributable. The candidates: C and C++ `clangd` (LLVM's standalone Windows build);
  JavaScript and TypeScript `typescript-language-server` with `typescript`, on a bundled Node.js; PHP
  `intelephense` on the same Node.js if its license allows redistribution, otherwise `phpactor`; C#
  `csharp-ls` (it loads projects through the .NET SDK, which C# developers have, so the SDK isn't
  bundled); Kotlin, JetBrains' Kotlin language server if it runs over standard input and output and may
  be redistributed, otherwise `kotlin-language-server`, with a bundled Java runtime if the server needs
  one (Eclipse Temurin). Each is pinned to an exact version, checked against its SHA-256, and credited
  in `THIRD-PARTY-NOTICES.md` with its license. ➕ Their versions and checksums live in Phase 3's
  `tools.json`, and `Update-Tools.ps1` (with npm's registry added) opens a pull request when one moves.
- ➕ **More languages through a server catalog** (the user's decision, 2026-12-20). An embedded catalog
  (`src/Stilion/Lsp/LanguageServerCatalog.json`) lists, per language, its language ids, its server, how
  Stilion gets it and how it starts (the executable, or the runtime and script, and the arguments,
  relative to the server's folder). Three ways to get one:
  - **bundled**: the five above, shipped by the installer;
  - **downloaded on request**: a server published upstream as one archive that runs as it is, or on a
    runtime Stilion bundles (a GitHub release's binary, or an npm package with no dependencies, on the
    bundled Node.js), such as `rust-analyzer` for Rust, `zls` for Zig, `serve-d` for D,
    `lua-language-server` for Lua, Pyright or basedpyright for Python, `taplo` for TOML and `marksman`
    for Markdown. Its version and checksums are in `tools.json`, and `ToolDownloader` fetches it;
  - **the language's own tools**: a server that runs inside its language's toolchain, which a developer
    in that language already has, such as `gopls` for Go, `ruby-lsp` for Ruby, `LanguageServer.jl` for
    Julia, `nimlangserver` for Nim, the Dart SDK's server, `sourcekit-lsp` for Swift, `fsautocomplete`
    for F#. Stilion finds it on `PATH` and, when it's missing, gives its install command to copy;
    Stilion never runs a package manager for the user.
  Task 6 checks each candidate (maintained, runs over standard input and output on Windows, its license)
  and records the result in `docs/language-servers.md`. A language with no TextMate grammar in
  TextMateSharp (Zig, D, Nim, TOML) may name a grammar in the catalog, downloaded with its server and
  imported as Phase 1 imports grammars, when its license allows.
- **Where bundled servers live**: `servers\<language>\` beside `stilion.exe`, shared runtimes in
  `servers\runtimes\` (`node`, `java`); during development `artifacts/servers/`, filled by
  `./scripts/Get-LanguageServers.ps1`. ➕ Phase 2's installer ships them all; any that's large (Task 6
  records the sizes; over about 50 MB with its runtime, such as a Java-based Kotlin server) is an
  installer component, checked by default, so the user can leave it out.
- ➕ **Servers added afterward** (the user's decision, 2026-12-20: a user who suddenly needs Python or
  Kotlin gets it without reinstalling): a downloadable server, or a bundled one left out at install, is
  downloaded on request into `%LOCALAPPDATA%\Oire\Stilion\tools\servers\<language>\<version>\`,
  with the runtime it needs (`tools\runtimes\`) when the installed one isn't there. Never beside
  `stilion.exe`, which Program Files doesn't allow (Phase 2's Decisions).
- **Which command runs**: a command the user set in Settings; otherwise the bundled server; otherwise ➕
  the downloaded one; otherwise the default command on `PATH` (a server the user installed). Only when
  none is found does the user hear of it, once, ➕ through a notification (Phase 2) with what they can
  do: Download for a server the catalog can download (a bundled one left out included), Copy Install
  Command for one that comes with its language's tools. Bundled servers are Windows programs for local
  folders; on WSL and SSH, Phase 5 uses the servers installed on the remote machine.
- **Focus stays in the editor** for completion and signature help. Announcements go through
  `IAnnouncer`; completion items are spoken only while the list is open and the user moves in it.
  Background work (diagnostics arriving, semantic tokens, underlines) is silent.
- **F4 and Shift+F4** walk the bottom pane's current result list, whichever of Search and References
  was filled last (a small `IResultList` both pages implement). ➕ In the code they are `CommandId.NextSearchResult` and
  `PreviousSearchResult`, "Next Search Result" and "Previous Search Result", and `SearchController.GoAsync` does the work:
  its order, its wrapping, what it says and the file it no longer waits for go to what both pages share, and the commands'
  names are chosen again then.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- ➕ A task that adds or changes a string the user sees translates it in every catalog in the same task
  (Phase 2's Decisions), so no catalog falls behind.
- Code changes come with tests for the new and changed behavior, success and error paths, against the
  scripted fake server (Task 4); interface changes add `AccessibilityInfo` checks and captured
  announcements.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Never block the GUI thread on a server: requests are awaited asynchronously, results applied on the
  GUI thread, and a result that arrives after the document changed is dropped (versions), never
  applied to the wrong text.
- Underlines and semantic colors go through WxKit's `TextCtrl.SetStyles` (Stilion's `TextColorizer`),
  under the same rules as coloring (`docs/architecture/coloring.md`): no undo entry, no modified flag,
  no selection change, no `TextChanged`, no event a screen reader announces; the silence tests cover
  them.
- CLAUDE.md's rules apply throughout. Before each task, read in full the `docs/architecture/` files that
  "Read first" gives for it; a task that makes one of them wrong updates it in the same change.
- When scope changes, update this plan: new tasks get a "➕" prefix,
  blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Start processes and make URIs through the workspace

#### Files
- Create: `src/Stilion.Engine/Workspaces/IWorkspaceProcess.cs`, `WorkspaceProcessStart.cs`,
  `LocalWorkspaceProcess.cs`
- Modify: `src/Stilion.Engine/Workspaces/IWorkspace.cs`, `LocalWorkspace.cs`
- Create: `tests/Stilion.Engine.Tests/Workspaces/LocalWorkspaceProcessTests.cs`, `WorkspaceUriTests.cs`

#### Steps
- [ ] `IWorkspace.StartProcessAsync(WorkspaceProcessStart, CancellationToken)`: a command, its
  arguments (a list, never one joined string), a working folder, extra environment variables. It
  returns an `IWorkspaceProcess`: `Input`, `Output` and `Error` streams, `WaitForExitAsync`, the exit
  code, `Kill` (the whole tree), `IAsyncDisposable`. A command that can't be found throws
  `WorkspaceException` with `WorkspaceError.ToolMissing`.
- [ ] `LocalWorkspaceProcess`: `Process` with redirected streams, no window, the command found on
  `PATH` with `PATHEXT` (so `intelephense` finds `intelephense.cmd`), started through `cmd.exe /c`
  only for `.cmd` and `.bat`, with every argument quoted for it.
- [ ] `IWorkspace.ToUri(path)` and `FromUri(uri)`: `file:///C:/x/y.cs` locally, with LSP's escaping
  (a space as `%20`, the drive letter's colon kept, `#` and `%` escaped), round-tripping every path.
- [ ] tests: a process echoes its input; its exit code and error stream; killing it ends the tree; a
  missing command gives `ToolMissing`; a `.cmd` on `PATH` starts; URI round trips with spaces, `#`,
  non-ASCII letters and a UNC path; on Linux, `/home/a b/x.cs`
- [ ] validation commands pass

### Task 2: Add a JSON-RPC endpoint with `Content-Length` framing

#### Files
- Create: `src/Stilion.Engine/JsonRpc/JsonRpcEndpoint.cs`, `IMessageFraming.cs`,
  `ContentLengthFraming.cs`, `JsonRpcError.cs`, `JsonRpcException.cs`, `JsonRpcEnvelope.cs`,
  `JsonRpcJsonContext.cs`, `IJsonRpcTrace.cs`
- Create: `tests/Stilion.Engine.Tests/JsonRpc/ContentLengthFramingTests.cs`, `JsonRpcEndpointTests.cs`

#### Steps
- [ ] `IMessageFraming`: reads and writes whole messages (UTF-8 JSON payloads) on a duplex pair of
  streams. `ContentLengthFraming`: LSP's base protocol, `Content-Length` and an optional
  `Content-Type`, `\r\n\r\n`, the payload; a malformed header is a protocol error that closes the
  connection.
- [ ] `JsonRpcEndpoint`: requests with integer ids and `SendRequestAsync<TParams, TResult>` taking
  `JsonTypeInfo<T>`s; notifications; handlers for incoming requests and notifications registered by
  method name; responses matched by id; cancellation sends `$/cancelRequest` and fails the task with
  `OperationCanceledException`; an error response throws `JsonRpcException` with its code and message;
  the connection closing fails every pending request. One reader loop on a background task; writes
  serialized with a lock; handlers called on the reader's thread, so callers post to the GUI thread.
- [ ] `IJsonRpcTrace`: every message in and out, for Phase 4's trace setting and the tests.
- [ ] tests: framing round trips, a payload split across reads, two messages in one read, a non-ASCII
  payload's length counted in bytes, a bad header; requests and responses out of order; cancellation;
  an error response; a server request answered by a handler; the stream closing mid-request
- [ ] validation commands pass, on Linux too

### Task 3: Declare the LSP types and convert positions

#### Files
- Create: `src/Stilion/Lsp/Protocol/` (one record per file: `Position`, `Range`, `Location`,
  `TextDocumentIdentifier`, `TextDocumentItem`, `TextDocumentContentChangeEvent`, `InitializeParams`,
  `ClientCapabilities` and its parts, `ServerCapabilities` and its parts, `CompletionItem`,
  `CompletionList`, `Hover`, `SignatureHelp`, `Diagnostic`, `DocumentSymbol`, `SymbolInformation`,
  `WorkspaceEdit`, `TextEdit`, `SemanticTokens`, and the params of each request), `src/Stilion/Lsp/LspJsonContext.cs`,
  `src/Stilion/Lsp/LspPositions.cs`
- Create: `tests/Stilion.Tests/Lsp/LspJsonContextTests.cs`, `LspPositionsTests.cs`

#### Steps
- [ ] The protocol records for the subset in the Decisions, as the 3.17 specification names them,
  serialized through `LspJsonContext` (camelCase, nulls omitted). Unions (`string | MarkupContent`,
  `Location | Location[] | LocationLink[]`, `CompletionItem[] | CompletionList`, `TextEdit |
  InsertReplaceEdit`, `DocumentSymbol[] | SymbolInformation[]`) get small converters registered in the
  context, AOT-safe.
- [ ] `LspPositions`: an editor position to an LSP `Position` and back through the document's
  `LineMap`; a `TextChange` to a `TextDocumentContentChangeEvent`'s range and text, computed against the
  text before the change (the tracker's old text).
- [ ] Markdown from hover and documentation turned into plain text for the read-only boxes (headings,
  lists and code blocks kept readable, links as their text, HTML stripped); a small
  `MarkdownToText` class in `Lsp`. ➕ Phase 2's `Utils/ReleaseNotes` already does most of it, for the update dialog:
  share what is common rather than write it twice. It takes Markdown alone, and leaves a tag as the text it is, so
  stripping HTML is this class's own. ➕ It also returns the links it found (each link's text and target),
  for the Documentation dialog's Links list (Task 13). C#'s `<see cref="..."/>` and PHP's `@see` reach
  the client as the server writes them: a link when the server makes one, otherwise text; a cref the
  server leaves as XML shows as its name ("see String.Format"), never as markup.
- [ ] tests: real messages from the specification's examples and from `clangd` and
  `typescript-language-server` traces deserialize; each union both ways; positions with emoji, tabs and
  CRLF files; a multi-line change's range; markdown samples
- [ ] validation commands pass, including `./scripts/Test-Publish.ps1` (the converters under Native AOT)

### Task 4: Write a scripted fake language server for the tests

#### Files
- Create: `tests/Stilion.Tests/Lsp/FakeServer/FakeLanguageServer.cs`, `FakeServerScript.cs`,
  `FakeServerStep.cs`, `FakeServerRecording.cs`
- Modify: `tests/Stilion.Tests/Program.cs` (a `--fake-language-server <script>` mode)
- Create: `tests/Stilion.Tests/Lsp/FakeServer/FakeLanguageServerTests.cs`

#### Steps
- [ ] `FakeLanguageServer`: speaks the base protocol over a pair of streams, answers `initialize` with
  the capabilities its script gives, and follows the script: canned responses per method (matching on
  the request's params where the script says so), notifications to send after a given message
  (diagnostics after `didChange`), a delay, a crash (exit with a code) after the Nth message. It records
  every message it receives, in order.
- [ ] Two ways to run it: in-process over `System.IO.Pipelines` pipes, for most tests; and as a real
  process, the test executable started with `--fake-language-server <script.json>` (its `Program.cs`
  runs the fake instead of the tests), for the manager's start, crash and restart tests through
  `LocalWorkspace`.
- [ ] tests: the fake answers `initialize`; a scripted response comes back; it records `didOpen` and
  `didChange`; the process mode crashes when told
- [ ] validation commands pass

### Task 5: Keep a server in step with the documents

#### Files
- Create: `src/Stilion/Lsp/LanguageClient.cs`, `src/Stilion/Lsp/OpenDocument.cs`,
  `src/Stilion/Lsp/LanguageIds.cs`
- Create: `tests/Stilion.Tests/Lsp/LanguageClientTests.cs`

#### Steps
- [ ] `LanguageClient` over a `JsonRpcEndpoint`: `initialize` with the client capabilities this phase
  supports (see Technical details), the workspace folder's URI as the root, `positionEncodings:
  ["utf-16"]`, ➕ `locale` (the Decisions); `initialized`; `shutdown` then `exit` on disposal, killing
  the process if it doesn't exit within 2 seconds.
- [ ] Document sync: `didOpen` with the language id (`LanguageIds`: `csharp`, `php`, `c`, `cpp`,
  `javascript`, `javascriptreact`, `typescript`, `typescriptreact`, `kotlin`, ➕ and the catalog's other
  languages' ids, LSP's own where it names one: `rust`, `go`, `python`, `ruby`, `lua`, `julia`, and so
  on), version 1 and the text;
  each `TextChange` from the page's `Edited` becomes an incremental `didChange` with the next version,
  or a full one when the server only takes full sync; `didSave` after saving; `didClose` when the tab
  closes. Changes are sent in order from a queue off the GUI thread, never blocking typing.
- [ ] Requests carry the version they were made for; a result for an older version is dropped.
- [ ] tests (fake server): the initialize exchange and capabilities sent, ➕ `locale` with the interface
  language; typing sends incremental
  changes whose ranges, applied to the old text, give the new text (the fake applies them and compares);
  a full-sync server gets the whole text; a paste over a selection spanning lines; undo; save and close;
  shutdown and exit; a server that doesn't exit is killed
- [ ] validation commands pass

### Task 6: Pick and fetch the bundled servers, ➕ fill the catalog, and ship them in the installer

#### Files
- Create: `scripts/Get-LanguageServers.ps1`, `docs/language-servers.md`, ➕
  `src/Stilion/Lsp/LanguageServerCatalog.json`
- Modify: `THIRD-PARTY-NOTICES.md`, `.github/workflows/dotnet.yml` (if any test needs the servers), ➕
  `src/Stilion/Tools/tools.json`, `scripts/Update-Tools.ps1` (npm's registry), `installer/stilion.iss`,
  `installer/Build-Installer.ps1`, `installer/Test-Installer.ps1`

#### Steps
- [ ] For each language, choose the server and runtime the Decisions describe: check each candidate is
  maintained, runs over standard input and output on Windows, and has a license that allows bundling
  (read the license, not a summary; intelephense's and JetBrains' Kotlin server's terms above all). Record
  in `docs/language-servers.md`, per language: the server, its version, its license, its runtime, its
  size with the runtime, whether it's an installer checkbox, and any server it was chosen over and why.
- [ ] ➕ Do the same for the catalog's other languages (the Decisions' candidates, and any other language
  with a maintained server), and record how each is got: downloaded on request (it must run from one
  upstream archive as it is, or on the bundled Node.js with no dependencies to install) or found with its
  language's tools (with its install command for Windows and for Linux, for Phase 5). Write the catalog,
  with every server's start command; a downloadable one's version and checksums go in `tools.json`.
- [ ] `Get-LanguageServers.ps1`: downloads every chosen server and runtime at its pinned version, checks
  each archive's SHA-256 (written in the script), and lays them out in `artifacts/servers/` exactly as
  under `servers\` in the installed app; npm-based servers are installed with npm from a lockfile into
  their folder (`npm ci --omit=dev`), run on the bundled Node.js. It does nothing when the right versions
  are there and fails loudly on a checksum mismatch.
- [ ] Each server's start command, relative to its folder, goes in ➕ the catalog (the executable or the
  runtime and script, the arguments), which the manager reads, so a server's layout changes without
  code changes. ➕ The versions and checksums `Get-LanguageServers.ps1` uses are `tools.json`'s, and
  `Update-Tools.ps1` learns npm's registry (the latest version and the tarball's integrity hash) for the
  npm-based servers.
- [ ] ➕ The installer ships the bundled servers: one Inno Setup component per server, labeled with the
  language and the server ("Kotlin (Kotlin language server and its Java runtime)") and its size; small
  ones always installed, large ones checked by default, the runtimes as dependent components installed
  when any server needing them is. `Build-Installer.ps1` runs `Get-LanguageServers.ps1`;
  `Test-Installer.ps1` checks every server is there with all components and that a large one is left out
  when its component is unchecked (`/COMPONENTS=`). The components
  page is checked with JAWS and NVDA in the manual check.
  ➕ The components' texts go into `installer/Languages/Custom.<code>.isl` in all six languages. Every file goes into
  `[Files]` and `Test-Installer.ps1`'s own list, and `installer/README.md` says what is installed. Check that an update
  (`/UPDATE`, silent) keeps the components the user chose.
- [ ] `THIRD-PARTY-NOTICES.md` credits each bundled server and runtime with its license text.
- [ ] validation commands pass, and `./scripts/Get-LanguageServers.ps1` fills `artifacts/servers/`, ➕
  and `./installer/Build-Installer.ps1 -AllowDirty` and `./installer/Test-Installer.ps1` pass

### Task 7: Start servers lazily, report missing ones, restart crashed ones

#### Files
- Create: `src/Stilion/Lsp/LanguageServerManager.cs`, `src/Stilion/Lsp/LanguageServerState.cs`,
  `src/Stilion/Lsp/LanguageServerDefaults.cs`, `src/Stilion/Lsp/BundledServers.cs`,
  `src/Stilion/Lsp/LspTraceLogger.cs`
- Create: `src/Stilion/Services/Configuration/LanguageServerSettings.cs`, `LanguageServerCommand.cs`
- Create: `src/Stilion/Ui/SettingsPages/LanguageServersSettingsPage.cs`
- Modify: `src/Stilion/Ui/MainWindow.cs` (the status bar), `CommandCatalog.cs`, `SettingsJsonContext.cs`,
  ➕ `src/Stilion/Services/Configuration/AppSettings.cs` (the `languageServers` section),
  `src/Stilion/Ui/Dialogs/SettingsDialog.cs` (the page)
- Create: `tests/Stilion.Tests/Lsp/LanguageServerManagerTests.cs`

#### Steps
- [ ] `LanguageServerManager`, one per window: a document of a language with a command starts that
  language's server once, through `IWorkspace.StartProcessAsync`, and every later document of it joins
  the same client. A large file gets no server.
- [ ] `BundledServers` finds a language's bundled server through ➕ the catalog under `servers\` beside
  `stilion.exe`, or `artifacts/servers/` above it in development, ➕ or downloaded under the `tools`
  folder, and builds its command with the bundled (or downloaded) runtime. The manager runs, in order:
  the command set in Settings, the bundled server, ➕ the downloaded one, the default command on `PATH`
  (the Decisions' order).
- [ ] When none is found, it says once per language per session, ➕ in a notification (Phase 2) for
  that window, with its actions: for a server Stilion bundles but the user left out at install, "The
  Kotlin language server isn't installed." with Download; for one the catalog downloads, "Python files
  can get IntelliSense from Pyright, 12 MB." with Download (the size from `tools.json`); for one that
  comes with its language's tools, "Go files need gopls for IntelliSense." with Copy Install Command;
  for a server that needs something not bundled, what's missing ("The C# language server needs the
  .NET SDK. Install it from dot.net."); and it logs it. ➕ Download runs `ToolDownloader` with its
  progress on the status bar, then starts the server for the documents already open, and announces
  "Pyright is ready." once.
- [ ] A server that exits unexpectedly restarts, reopening its documents, up to 3 times in 3 minutes;
  after that the status bar says "C# language server stopped." and Go, Restart Language Server (also in
  the command palette) starts it again; ➕ a notification says the same, with Restart. Each stop and
  restart is logged; the user hears only the final stop, once: ➕ `NotificationCenter.Post` announces it, so nothing
  else does. The notification has a key for the language and the window it concerns.
- [ ] ➕ Every server has ended before Stilion's own process does. An update's installer waits for `stilion.exe` alone,
  and couldn't replace the files of a server that still runs from `servers\`.
- [ ] Settings: `languageServers.commands` per language (command and arguments), empty by default,
  meaning the bundled server; `languageServers.trace` logs every message to `logs\lsp-<language>.log`
  through `LspTraceLogger`. The settings page lists the languages, each saying which server runs now
  ("Bundled: clangd 19.1", ➕ "Downloaded: rust-analyzer 2026-12-15", "Not installed") and with a labeled
  command field and an arguments field to override it, ➕ a Download button for a server the catalog can
  download that isn't there, and a Remove button for a downloaded one; and Restart applies changes.
- [ ] tests (the fake server in process mode, laid out as a bundled server under a temporary `servers`
  folder): lazy start on the first document only; two documents share one server; the order Settings,
  bundled, ➕ downloaded, `PATH`; each missing-server notification once, with its actions; ➕ Download
  from a local test server starts the server for the open documents; a crash restarts and reopens
  documents; the fourth crash in 3 minutes stops and the status bar and a notification say so; Restart
  works; trace writes the log
- [ ] validation commands pass

### Task 8: Store diagnostics, underline them, and count them

#### Files
- Create: `src/Stilion/Lsp/DiagnosticStore.cs`, `src/Stilion/Coloring/DiagnosticUnderliner.cs`
- Modify: `src/Stilion/Coloring/TextColorizer.cs` (underlines), `src/Stilion/Ui/MainWindow.cs` (the
  problems field)
- Create: `tests/Stilion.Tests/Lsp/DiagnosticStoreTests.cs`, `tests/Stilion.Tests/Coloring/DiagnosticUnderlinerTests.cs`
- Modify: `tests/Stilion.Tests/Accessibility/ColoringSilenceTests.cs`

#### Steps
- [ ] `DiagnosticStore`: per window, the latest `publishDiagnostics` per URI, with each diagnostic's
  severity, range, message, source and code; it raises `Changed` with the URIs that changed, on the GUI
  thread. Ranges in an open document shift with its edits until the server publishes again.
- [ ] `DiagnosticUnderliner`: underlines errors and warnings in view with a wavy underline in red or
  amber (information and hints get none), through `TextColorizer` and WxKit's `SetStyles`
  (`TextStyle.Underline = TextUnderline.Special`, the wavy line, with `UnderlineColor`, and
  `TextUnderline.None` to take one away; a style that sets only the underline leaves the colors as
  they are), so it stays out of the undo history and the modified flag as colors do, and setting
  only what differs from what the text shows, as `ShownColorTracker` does for colors.
- [ ] The status bar's problems field: "2 errors, 1 warning", "No problems", or empty with no server.
  It changes silently. ➕ The field is there, 10 wide while it was empty: give it its room in
  `MainWindow.FieldWidths` (90 for the English), and check the longest translation.
- [ ] tests: the store replaces, clears and shifts ranges with edits; underlining keeps the text,
  selection, undo history and modified flag (the `ColoringLeavesEditingAloneTests` checks) and raises nothing a
  screen reader announces (a silence test beside the coloring ones, with its control test); the status
  bar's text
- [ ] validation commands pass

### Task 9: The Problems pane, F8, and the problem sound

#### Files
- Create: `src/Stilion/Ui/Panes/ProblemsPane.cs`, `src/Stilion/Lsp/ProblemNavigator.cs`,
  `src/Stilion/Lsp/ProblemSoundPlayer.cs`, `src/Stilion/Sounds/problem.wav` (embedded)
- Create: `src/Stilion/Services/Configuration/IntelliSenseSettings.cs` (with its first setting,
  `problemSound`)
- Modify: ➕ `src/Stilion/Ui/MainWindow.cs` (the commands, and the page, which `BottomPane.Add` takes: neither
  `CommandCatalog.cs` nor `BottomPane.cs` changes for one), ➕
  `src/Stilion/Services/Configuration/AppSettings.cs` (the `intelliSense` section)
- Create: `tests/Stilion.Tests/Ui/Panes/ProblemsPaneTests.cs`, `tests/Stilion.Tests/Lsp/ProblemNavigatorTests.cs`

#### Steps
- [ ] `ProblemsPane`, a page of the bottom pane (View, Problems, Ctrl+Shift+M): a tree labeled
  "Problems", ➕ shaped as the search results are (asked on 2026-12-20), files as roots
  ("Program.cs, src, 2 errors, 1 warning"), problems under them ("Error:
  ';' expected. Line 12, column 5. csharp-ls CS1002."), sorted by line; it updates from the store
  without moving the focus or the selection; Enter opens the problem's location with its range selected.
  ➕ Every line and column shown is the text's, through `LineMap`, never RichEdit's display lines.
- [ ] `ProblemNavigator`: Go, Next Problem (F8) and Previous Problem (Shift+F8): from the caret through
  the current file's problems, then the next file's, wrapping; it moves the caret to the problem's start,
  selects its range, and announces "Error: ';' expected. Line 12." (the editor's own reading of the line
  follows). No problems: "No problems."
- [ ] `ProblemSoundPlayer`: when the caret moves onto a line with an error or a warning (from another
  line, not while typing on it), plays a short sound (WxKit `Sound.FromStream` from the embedded WAV,
  one for errors and a softer one for warnings, made for Stilion or under a license that allows it,
  credited in `THIRD-PARTY-NOTICES.md`), if the `problemSound` setting is on (default on).
- [ ] tests: the pane's tree from a store's contents and its updates, without the selection moving;
  Enter opens; F8 and Shift+F8 order across files and wrapping, with their announcements; the sound
  plays on arriving at a problem line and not while typing on it (a fake player)
- [ ] validation commands pass

### Task 10: Complete: request, filter and apply

#### Files
- Create: `src/Stilion/Lsp/CompletionSession.cs`, `src/Stilion/Lsp/CompletionCandidate.cs`,
  `src/Stilion/Lsp/SnippetText.cs`
- Create: `tests/Stilion.Tests/Lsp/CompletionSessionTests.cs`, `SnippetTextTests.cs`

#### Steps
- [ ] `CompletionSession`: opens at the caret on a trigger (an identifier character typed when the
  trigger setting is Automatic, a server trigger character, or Ctrl+Space), requests completion, and
  keeps the items. Typing more filters them on the client (`filterText` or the label, prefix then
  fuzzy, the server's `sortText` order kept among equals) and asks again only when the list was
  incomplete. Typing a character that can't be in an identifier, moving the caret off the word, or
  Escape closes it.
- [ ] Accepting an item applies its `textEdit` (insert or replace range) or `insertText`, then its
  `additionalTextEdits` (a `using`, an `import`), as one undoable edit, caret after the inserted text.
  `SnippetText` turns a snippet into plain text: placeholders become their default text, the caret goes
  to `$0` (or the first tab stop), choices take their first option; full snippet editing comes after v1.
- [ ] Items are resolved (`completionItem/resolve`) when shown in the documentation box or spoken, if
  the server supports it, once each.
- [ ] tests (fake server): a trigger opens; typing filters and keeps the server's order; an incomplete
  list asks again; accepting a `textEdit`, a plain `insertText`, a snippet and an item with an extra
  edit, each undone in one step; non-identifier characters and caret moves close it; a stale response
  (an older version) is dropped
- [ ] validation commands pass

### Task 11: The completion popup and its keyboard

#### Files
- Create: `src/Stilion/Ui/CompletionPopup.cs`, `src/Stilion/Lsp/CompletionFeedback.cs`,
  `src/Stilion/Sounds/completion.wav` (embedded), `src/Stilion/Ui/SettingsPages/IntelliSenseSettingsPage.cs`
- Modify: `IntelliSenseSettings.cs` (completion trigger, Enter accepts, feedback mode), `src/Stilion/Ui/EditorPage.cs`
- Create: `tests/Stilion.Tests/Ui/CompletionPopupTests.cs`, `tests/Stilion.Tests/Lsp/CompletionFeedbackTests.cs`

#### Steps
- [ ] `CompletionPopup`: a `PopupWindow` (not transient: it must not take the focus) under the caret
  (`EM_POSFROMCHAR`, flipped above near the screen's bottom), a list of items with their kind and a
  documentation box beside the selected one, sized with `FromDip`. Mouse: a click selects, a double
  click accepts, the wheel scrolls. The editor keeps the focus throughout.
- [ ] While it's open, the editor's key handling routes Up, Down, Page Up, Page Down, Home and End
  (Home and End only after moving in the list) to the list; Tab always accepts; Enter accepts only
  after a move in the list when the setting is "after moving" (the default), otherwise always, and
  otherwise inserts a line break and closes the list; Escape closes it.
- [ ] `CompletionFeedback`: when the user moves in the list, announce the item and its kind ("ToString,
  method"), interrupting the previous one; nothing is said for items not moved to. When the list opens
  by itself, give the feedback mode's signal: a short sound (default), the first item spoken, or
  nothing. A list opened with Ctrl+Space says the first item.
- [ ] The IntelliSense settings page: completion trigger (automatic or Ctrl+Space only), Enter accepts
  (after moving, or always), feedback for a list that opens by itself (sound, speech, silent), ➕
  parameter documentation (Task 12), and the problem sound from Task 9, each labeled.
- [ ] tests: the popup never takes the focus (the editor stays focused, MSAA focus too); each key's
  effect with both Enter settings; announcements per move through `CapturingAnnouncer`; the three
  feedback modes; mouse selection and acceptance with simulated clicks
- [ ] validation commands pass

### Task 12: Speak signature help

#### Files
- Create: `src/Stilion/Lsp/SignatureHelpController.cs`, `src/Stilion/Ui/SignaturePopup.cs`
- Modify: `CommandCatalog.cs`, `src/Stilion/Ui/EditorPage.cs`
- Create: `tests/Stilion.Tests/Lsp/SignatureHelpControllerTests.cs`

#### Steps
- [ ] Typing `(` or `,` (and the server's signature trigger characters) requests signature help; the
  answer is spoken once: "WriteLine(string value), parameter 1 of 1: value." (the active signature, the
  active parameter's position and name). Typing `)` past the call closes it.
- [ ] ➕ The active parameter's documentation follows, short, when it has some (asked on 2026-12-20):
  its first sentence by default ("value: The value to write."), the whole of it, or none, as the
  `intelliSense.parameterDocumentation` setting says. Ctrl+K Ctrl+I while signature help is up opens
  the signature's whole documentation in the Documentation dialog (Task 13).
- [ ] Edit, Parameter Info (Ctrl+Shift+Space) asks again and speaks it; with several signatures, Up and
  Down while the popup is open move between them and speak each.
- [ ] `SignaturePopup` shows the same above the caret for sighted users, the active parameter in bold,
  never taking the focus; Escape closes it.
- [ ] tests: `(` and `,` speak the right parameter; ➕ its documentation's first sentence, the whole of
  it, or none, by the setting; no documentation adds nothing; no answer speaks nothing; Ctrl+Shift+Space
  speaks again; moving between signatures; the popup never takes the focus
- [ ] validation commands pass

### Task 13: Show hover documentation

#### Files
- Create: `src/Stilion/Ui/Dialogs/DocumentationDialog.cs`, `src/Stilion/Lsp/HoverController.cs`
- Modify: `CommandCatalog.cs`, `src/Stilion/Ui/EditorPage.cs`
- Create: `tests/Stilion.Tests/Lsp/HoverControllerTests.cs`, `tests/Stilion.Tests/Ui/Dialogs/DocumentationDialogTests.cs`

#### Steps
- [ ] Edit, Show Documentation (Ctrl+K Ctrl+I): requests hover at the caret and opens
  `DocumentationDialog`, a read-only multi-line text box labeled "Documentation" with the hover's text
  (through `MarkdownToText`), the caret at its start, and a Close button; Escape closes it and the focus
  returns to the editor. No documentation says "No documentation here." and opens nothing.
- [ ] ➕ When the documentation has links, a list labeled "Links" follows the text box, each item the
  link's text and where it goes; Enter on one opens a web link in the browser, and a file link (with its
  line, when it has one) in the editor, closing the dialog. A link Stilion can't open (a server's own
  scheme) keeps its text in the box and stays out of the list. Following a reference to a symbol by its
  name (`workspace/symbol`) comes after v1.
- [ ] ➕ Ctrl+K Ctrl+I while the completion list is open shows the selected item's documentation
  (resolved first, Task 10) in the same dialog; closing it returns to the editor with the list still
  open.
- [ ] For mouse users, resting the pointer on a word for half a second shows the same text in a
  tooltip-style popup that doesn't take the focus.
- [ ] tests: the dialog's MSAA names (editable text, read-only state; ➕ the Links list's name, shown
  only with links); Escape returns the focus; no hover gives the message; the markdown is readable; ➕ a
  web link opens through a fake browser starter, a file link in the editor at its line; a completion
  item's documentation
- [ ] validation commands pass

### Task 14: Go to definition and find references

#### Files
- Create: `src/Stilion/Lsp/NavigationController.cs`, `src/Stilion/Ui/Panes/ReferencesPane.cs`,
  `src/Stilion/Ui/Panes/IResultList.cs`
- Modify: `src/Stilion/Ui/Panes/SearchPane.cs` (implements `IResultList`), `CommandCatalog.cs`,
  `src/Stilion/Ui/EditorContextMenu.cs`
- Create: `tests/Stilion.Tests/Lsp/NavigationControllerTests.cs`, `tests/Stilion.Tests/Ui/Panes/ReferencesPaneTests.cs`

#### Steps
- [ ] Go, Go to Definition (F12): one location opens its file (or tab) with the symbol selected; several
  open a `FilterListDialog` of "file, line: preview" to choose from; none says "No definition found."
  A location outside the folder still opens through the workspace (a framework's source, for example),
  read-only if it can't be written.
- [ ] Go, Find All References (Shift+F12): fills `ReferencesPane`, a bottom pane page shaped like the
  search results (files as roots with counts, references as "Line 12: preview"), and announces "N
  references in M files." once. Enter opens a reference with it selected.
- [ ] `IResultList`: the search and references pages both implement it; F4 and Shift+F4 walk the one
  filled last, as the Decisions say.
- [ ] The editor's context menu gains Go to Definition, Find All References and Rename Symbol.
- [ ] tests (fake server): one, several and no definitions; references fill the pane and are announced
  once; F4 after references walks them, after a new search walks the search
- [ ] validation commands pass

### Task 15: Rename a symbol across files

#### Files
- Create: `src/Stilion/Lsp/RenameController.cs`, `src/Stilion/Lsp/WorkspaceEditApplier.cs`,
  `src/Stilion/Ui/Dialogs/RenameDialog.cs`
- Modify: `CommandCatalog.cs`, `src/Stilion/Coloring/Tom/ITextDocument.cs` (if `BeginEditCollection` is used)
- Create: `tests/Stilion.Tests/Lsp/RenameControllerTests.cs`, `WorkspaceEditApplierTests.cs`

#### Steps
- [ ] ➕ F2 depends on where the focus is (the user's decision, 2026-12-19): on a file or folder in the
  explorer it renames that item, as now; in the editor, on a symbol, it renames the symbol and every
  reference to it (a misspelled `initalizeComponent()` and the code calling it). So neither is an
  accelerator: the explorer keeps F2 as the tree's own key (`CommandMenu.Explorer`), and Rename
  Symbol takes F2 as the editor's own key, the way the explorer does, so a frame accelerator never
  takes it from either. Teach the catalog that a shortcut may be taken once per focus context (the
  explorer's tree and the editor) rather than once per window, keep refusing it twice within one
  context, and show F2 on both the explorer's context menu and Edit, Rename Symbol.
- [ ] Edit, Rename Symbol (F2 in the editor; F2 in the explorer still renames files):
  `prepareRename` when the server supports it (a symbol that can't be renamed says so); then
  `RenameDialog`, labeled "New name for X", the current name selected; Escape cancels.
- [ ] `WorkspaceEditApplier`: applies `changes` or `documentChanges` text edits (resource operations
  aren't offered in the client capabilities). Each file's edits are applied from last to first, as one
  undoable edit: through TOM's `BeginEditCollection` and `EndEditCollection` if msftedit groups them
  (test it), otherwise as one replacement spanning the first edit to the last. ➕ Phase 1's
  `Coloring/Tom/TomDocument.Replace` already replaces a range without moving the selection, and
  `ITextDocument` holds slots 20 and 21 as `UnusedBeginEditCollection` and
  `UnusedEndEditCollection`, typed once called. A file not open is
  opened in a tab, edited, and left unsaved, so the user reviews and saves.
- [ ] It refuses an edit for a document whose version doesn't match, saying "The file changed. Try the
  rename again." Afterward it announces "Renamed to Y in N places in M files."
- [ ] tests (fake server): a rename in one open file undone in one step; across an open and a closed
  file; a refused `prepareRename`; a stale version; the dialog's MSAA names and Escape
- [ ] validation commands pass

### Task 16: Go to Symbol

#### Files
- Create: `src/Stilion/Lsp/DocumentSymbols.cs`, `src/Stilion/Ui/Dialogs/GoToSymbolDialog.cs`
- Modify: `CommandCatalog.cs`
- Create: `tests/Stilion.Tests/Lsp/DocumentSymbolsTests.cs`, `tests/Stilion.Tests/Ui/Dialogs/GoToSymbolDialogTests.cs`

#### Steps
- [ ] `DocumentSymbols`: requests `textDocument/documentSymbol` for a document, caches it per version,
  and flattens `DocumentSymbol` trees (or takes `SymbolInformation` lists) into entries with their
  container ("Program.Main"), kind, and selection range.
- [ ] Go, Go to Symbol in File (Ctrl+Shift+O): a `FilterListDialog` labeled "Symbol" and "Symbols", in
  document order, each with its kind as the secondary text ("Main, method, in Program"); Enter moves
  the caret to the symbol's name, selected.
- [ ] With no server for the file, it says "Go to Symbol needs a language server for this file." and
  opens nothing.
- [ ] tests (fake server): nested symbols flattened with containers; `SymbolInformation` lists; the
  cache drops on a new version; Enter selects the name; no server's message
- [ ] validation commands pass

### Task 17: Move between methods (F7, Shift+F7)

#### Files
- Create: `src/Stilion/Lsp/MethodNavigator.cs`, `src/Stilion/Coloring/DeclarationScopeScanner.cs`
- Modify: `src/Stilion/Coloring/LineTokenizer.cs` (the state at a line's start, for scanning),
  `CommandCatalog.cs`
- Create: `tests/Stilion.Tests/Lsp/MethodNavigatorTests.cs`, `tests/Stilion.Tests/Coloring/DeclarationScopeScannerTests.cs`

#### Steps
- [ ] `MethodNavigator`: Go, Next Method (F7) and Previous Method (Shift+F7) move the caret to the start
  of the next or previous function, method or constructor declaration's name (document symbols of kinds
  Function, Method and Constructor), and announce its name and kind ("Main, method."). At the last or
  first, "No more methods."
- [ ] With no server, `DeclarationScopeScanner` finds declarations through TextMate scopes, tokenizing
  lines from their start states as far as needed in the direction of travel, only for the languages
  where Phase 0 (and Phase 1 for Kotlin) found declarations tell apart from calls: C++
  (`entity.name.function.definition.cpp`), PHP (`entity.name.function.php` inside `meta.function.php`),
  JavaScript (`entity.name.function.js` inside `meta.definition.function.js`,
  `meta.definition.method.js`, or `meta.definition.variable.js`), ➕ Kotlin
  (`entity.name.function.declaration.kotlin`, Phase 1's finding). For C# and other languages it says
  "Method navigation in C# needs the language server."
- [ ] F9 stays unassigned, for breakpoints later.
- [ ] tests: with the fake server's symbols, F7 and Shift+F7 order and announcements; without a server,
  the scanner finds C++, PHP, JavaScript and ➕ Kotlin declarations and skips calls, on samples from
  `SampleSources` (which has no Kotlin: a Kotlin sample of the test's own); C# without a server gives
  the message
- [ ] validation commands pass

### Task 18: Color with semantic tokens

#### Files
- Create: `src/Stilion/Lsp/SemanticTokensClient.cs`, `src/Stilion/Coloring/SemanticOverlay.cs`,
  `src/Stilion/Coloring/SemanticTokenScopes.cs`
- Modify: `src/Stilion/Coloring/ColoringController.cs`, `ThemeColors.cs` (semantic token colors and the
  theme's `semanticHighlighting` flag)
- Create: `tests/Stilion.Tests/Lsp/SemanticTokensClientTests.cs`, `tests/Stilion.Tests/Coloring/SemanticOverlayTests.cs`

#### Steps
- [ ] `SemanticTokensClient`: after the document settles (300 ms without an edit), requests
  `semanticTokens/full` (or `full/delta` when supported, applying the edits to the previous data),
  decodes the relative encoding with the server's legend into absolute ranges, and drops answers for
  older versions.
- [ ] `SemanticTokenScopes`: a token type and its modifiers to a color, through the theme's
  `semanticTokenColors` when it has them, otherwise VS Code's standard mapping from semantic token
  types to TextMate scopes (see Technical details) looked up in the theme. Only themes that enable
  semantic highlighting (Light+ and Dark+ do) use the overlay.
- [ ] `SemanticOverlay`: merges with the tokenizer's runs, the semantic color winning within its range;
  edits shift its ranges and drop the ones they touch until the next answer, so a stale color never
  lands on new text. `ColoringController` colors the merged runs, setting only what differs, as now:
  ➕ through `TextColorizer` (WxKit's `SetStyles`), with `ShownColorTracker` keeping what each line
  shows, never a colorizer of its own.
- [ ] tests: decoding with emoji and multi-line tokens; delta edits; the mapping in Light+ and Dark+
  (a class name, a parameter, a property); merging and shifting; the overlay's colors keep the control
  clean and silent (the existing rules' tests run with an overlay)
- [ ] Measure keystroke to colored with a server attached (the fake server, answering semantic tokens
  for the 5,000-line sample) against the 16 ms budget; record the numbers
- [ ] validation commands pass

### Task 19: Smoke-test the real servers nightly

#### Files
- Create: `.github/workflows/language-servers.yml`, `tests/Stilion.Tests/Lsp/RealServers/RealLanguageServerTests.cs`,
  sample projects under `tests/Stilion.Tests/Lsp/RealServers/Samples/` (one small project per language)

#### Steps
- [ ] `RealLanguageServerTests`, in the `RealLanguageServers` trait (skipped from the normal run): for
  each bundled ➕ and downloadable server, open its sample project through `LocalWorkspace` and `LanguageServerManager`,
  open a file, and check: initialize succeeds; a deliberate error arrives as a diagnostic; completion at
  a member access returns the expected member; go to definition finds a method; document symbols list
  the class. A server missing from `artifacts/servers/` fails the test, naming
  `./scripts/Get-LanguageServers.ps1`.
- [ ] `language-servers.yml`: nightly (`schedule`, plus `workflow_dispatch`) on `windows-latest`: run
  `./scripts/Get-LanguageServers.ps1` (the versions are pinned there, so a failure means our code or a
  bump we made, never a server changing under us), make sure the .NET SDK is present for `csharp-ls`,
  then run the trait. A second step installs each server's latest version the usual way (npm, `dotnet
  tool`, LLVM) and runs the trait again without failing the job, so a breaking upstream release shows up
  before we bump to it.
- [ ] Run it by hand once, and record any server quirk found in this plan (for example a server needing
  `workspace/configuration` answers).
- [ ] validation commands pass, and the nightly workflow passes when run with `workflow_dispatch`

### Task 20: Update documentation

#### Steps
- [ ] README: IntelliSense and its keys (completion, Ctrl+Space, Ctrl+Shift+Space, Ctrl+K Ctrl+I, F12,
  Shift+F12, F2, F7, Shift+F7, F8, Shift+F8, Ctrl+Shift+O, Ctrl+Shift+M), which servers Stilion bundles
  and what they need (the .NET SDK for C#), ➕ which it downloads on request and which come with their
  language's tools, how to use another server through Settings, and
  `./scripts/Get-LanguageServers.ps1` for development. ➕ `CHANGELOG.md`, `[Unreleased]`.
- [ ] `docs/architecture/language-servers.md`, new and listed in CLAUDE.md's "Where the details are":
  the JSON-RPC endpoint in the Engine and the LSP client in the app, ➕ free of WxKit; the server
  catalog and the three ways to get a server; versions on every request, stale answers dropped;
  underlines and semantic colors under the coloring rules; completion never takes the focus; the fake
  server and how to script it; the real-server trait.
- [ ] Tick Phase 4 in `docs/plans/000-master-plan.md`, and change later phases if this one changed them.
- [ ] validation commands pass

## Technical details

### Client capabilities offered

`general.positionEncodings: ["utf-16"]`; `textDocument.synchronization` (`didSave`, no `willSave`);
`completion` (`snippetSupport: true`, `resolveSupport` for `documentation` and `detail`,
`insertReplaceSupport: true`, `documentationFormat: ["markdown", "plaintext"]`, `contextSupport: true`);
`hover` (`contentFormat: ["markdown", "plaintext"]`); `signatureHelp` (`parameterInformation.labelOffsetSupport:
true`, `contextSupport: true`); `definition`, `references`; `documentSymbol`
(`hierarchicalDocumentSymbolSupport: true`); `rename` (`prepareSupport: true`); `publishDiagnostics`
(`versionSupport: true`); `semanticTokens` (`requests.full.delta: true`, `formats: ["relative"]`, the
standard token types and modifiers); `workspace.workspaceEdit` (`documentChanges: true`,
`resourceOperations: []`); `workspace.configuration: true`; `window.workDoneProgress: true`. No code
actions, formatting, folding, inlay hints or call hierarchy in v1.

### Semantic token types to TextMate scopes (VS Code's fallbacks)

`namespace` `entity.name.namespace`; `type` `entity.name.type`; `class` `entity.name.type.class`;
`enum` `entity.name.type.enum`; `interface` `entity.name.type.interface`; `struct`
`entity.name.type.struct`; `typeParameter` `entity.name.type.parameter`; `parameter`
`variable.parameter`; `variable` `variable.other.readwrite`; `property` `variable.other.property`;
`enumMember` `variable.other.enummember`; `function` `entity.name.function`; `method`
`entity.name.function.member`; `macro` `entity.name.function.preprocessor`; `keyword` `keyword.control`;
`comment` `comment`; `string` `string`; `number` `constant.numeric`; `regexp` `constant.regexp`;
`operator` `keyword.operator`; with the `readonly` modifier on a variable, `variable.other.constant`.
Check this table against VS Code's `tokenClassificationRegistry` defaults before relying on it.

### Flow of one keystroke with a server

1. The user types; RichEdit changes; the page's tracker gives a `TextChange` (`Edited`).
2. The coloring controller colors, as before; nothing below waits for a server.
3. `LanguageClient` queues an incremental `didChange` (version N) and a background task sends it.
4. If the character triggers completion or signature help, the request (for version N) goes after the
   change; its answer is posted to the GUI thread and dropped if the version moved on.
5. 300 ms after the last edit, semantic tokens are requested; diagnostics arrive whenever the server
   publishes them; both are applied silently to the lines in view.

## Post-completion

- **Manual check with JAWS and NVDA, by the user**: completion as you type (the sound, then moving
  through items with their kinds spoken, Tab and Enter), signature help on `(` and `,` ➕ with the
  parameter's first sentence, hover in its box ➕ with its Links list, F12 and Shift+F12, rename, F8 through problems with the sound, F7 through methods in C# with a
  server and in C++ without one; that underlines and semantic colors stay silent; Insert+F reports the
  underline; ➕ the installer's components page; a Python file's download notification, and the server
  working after it.
- Phase 5's plan (`006-agent-and-wsl.md`) was written before this phase landed: check its names against
  what this phase built, and update it before it starts.
