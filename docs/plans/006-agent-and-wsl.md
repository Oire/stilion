# Phase 5: agent and WSL

## Overview

Until now every folder is local. This phase opens folders inside WSL distributions, through an agent:
a small Linux program, built from the same Engine as the app, that Stilion uploads and starts on the
other side and talks to over one stdin and stdout pipe. The app's `RemoteWorkspace` implements the same
`IWorkspace` as `LocalWorkspace`, so the explorer, the editor, search and language servers work
remotely without knowing it. Phase 6 adds SSH on top of the same agent; only the transport differs.

The phase also brings the `stilion` command to the remote side: typing `stilion file.cs` in a WSL terminal
opens the file in the Stilion window connected to that distribution.

See `docs/plans/000-master-plan.md`, "Architecture", for the binding design: the wire's framing and
channels, the bootstrap, the remote `stilion` command, and the error handling for lost connections.

**Written before Phases 1 to 4 landed.** This plan names types their plans (`002` to `005`, or their
copies in `completed/`) create: `IWorkspace` and its operations (files, `Watch`, `SearchAsync`,
`ListFilesAsync`, `StartProcessAsync`, `ToUri`), `LocalWorkspace`, `WorkspaceException` and
`WorkspaceError`, `JsonRpcEndpoint` and `IMessageFraming`, `RipgrepLocator`, `MainWindow`,
`ExplorerPane`, `DocumentService`, `DiskChangeWatcher`, `LanguageServerManager`, `CommandLineRouter`,
`SessionService`, `IAnnouncer`, the second test project `tests/Stilion.Engine.Tests` and the
`engine-linux` CI job. Before Task 1, check each against the code and update this plan where they
differ (mark the changes with "➕"). ➕ Phase 2 (`completed/003-first-release.md`, added on 2026-12-20) built the
bottom pane, notifications (`NotificationCenter`), the installer and the release script; Phase 3
built `tools.json` and `ToolDownloader`; Phase 4 built the server catalog
(`LanguageServerCatalog.json`). ➕ What Phase 2 left for later phases (strings and catalogs, letters, right to left,
the tests' parts) is listed in Phase 3's plan (`004-navigation-and-search.md`, or its copy in `completed/`) and holds
here too: a remote path, in a field or a list, reads left to right in Hebrew.

➕ **What Phase 3 left for this one**, checked on 2026-12-24 (`docs/architecture/search.md` has the rules):

- `RipgrepLocator` looks beside the running program already, so the agent finds the `rg` uploaded beside it with no
  `STILION_RG`, which stays for whoever wants another.
- `SearchBatch` holds the summary itself, null in every batch but the last, which has no files. A refused query is a
  `SearchException` and the rest a `WorkspaceException`, so both cross the wire. What a search went on without, such as a file
  that couldn't be read, reaches the app's log through a callback of `LocalWorkspace`: the agent needs a notification for it.
- `RipgrepSearcher` is told whether the files' names ignore letter case: not on Linux. `SearchPatterns.Read` is told whether
  the folder is on Windows, where `\` in a pattern becomes `/`.
- `WorkspaceError.ToolMissing` has the app offer ripgrep for Windows (`RipgrepController.TellMissing`), which is no help on a
  remote: there the bootstrap uploads it again.
- `RipgrepLocator` looks in `artifacts/tools/ripgrep/linux-x64/` on every Linux: with an arm64 archive in `tools.json`, it
  must choose the folder by the processor. A musl machine uses `linux-x64`'s, which is static.
- `ToolDownloader` takes the `win-x64` archive alone, and `Get-Ripgrep.ps1` every platform `tools.json` lists for ripgrep.

## Done when

- [ ] the agent publishes for linux-x64, linux-arm64 and linux-musl-x64 (Native AOT, or self-contained
  single-file where AOT fails), on Linux CI runners and in WSL during development
- [ ] File, Connect lists the WSL distributions and the recent remote folders; choosing a distribution
  and a folder opens it in a window titled with `[WSL: <distribution>]`, with the connection in the
  status bar
- [ ] the bootstrap checks `uname -sm`, uploads the agent (and a Linux `rg`) to
  `~/.stilion/agent/<version>/` only when missing, in one session, starts it, and both sides compare
  versions; a wrong version is uploaded again
- [ ] in a WSL folder, the explorer, opening and saving (keeping permissions and symlinks), file
  watching, search, Quick Open and language servers all work, the servers running inside WSL with their
  bytes passed through untouched
- [ ] a lost connection is shown in the status bar and announced once; open files stay editable; Save
  says "Not connected, your changes are kept."; reconnecting tries after 1, 2, 5, 10 and then every 30
  seconds, and File, Reconnect tries at once; afterward open files are checked against disk; an agent
  crash is a lost connection
- [ ] `stilion <path>` inside WSL opens the folder or file in the window connected to that distribution;
  with no agent running it says Stilion isn't connected to this machine and exits 1; the bootstrap's
  links never overwrite a file they didn't make
- [ ] on the Linux runner, the real agent is tested over stdin and stdout, and the `stilion` command end to end
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Stilion.slnx`
- test: `./scripts/Test-App.ps1`
- Engine and agent tests: `dotnet test --project tests/Stilion.Engine.Tests`
- format check: `dotnet format Stilion.slnx --verify-no-changes`
- ➕ catalogs: `./scripts/Check-Catalogs.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- agent publish (from Task 1; in WSL with the .NET SDK and clang, or on Linux): `./scripts/Publish-Agent.ps1`
- ripgrep: `./scripts/Get-Ripgrep.ps1`
- installer (it really installs on the computer, so only once its user has agreed): ➕
  `./installer/Build-Installer.ps1 -AllowDirty`, then `./installer/Test-Installer.ps1`
- measurements (not in CI, with JAWS running): `./scripts/Measure-Performance.ps1`

## Context

### Read first

- The conventions: `CLAUDE.md` (above all Layering, Dependencies and Threading), and from
  `docs/architecture/`:
  - `files-and-session.md`: before Tasks 4, 6 and 9 to 12 (the workspace, its watching, saving, the
    session, the command line).
  - `search.md`: before Tasks 5 and 10; `language-servers.md`: before Tasks 2 (framing), 5 and 10.
  - `notifications.md`: before Task 11 (a lost connection); `releasing.md`: before Task 13.
  - `localization.md`: before any task that adds a string the user sees.
  - `testing.md`: before writing any test in `tests/Stilion.Tests`.
- The master plan's "Architecture" and "Error handling", and the Decisions of the Phase 1 to Phase 4
  plans.
- .NET on Linux: Native AOT needs `clang` and `zlib1g-dev` (or their equivalents) on the build machine;
  a linux-musl-x64 AOT build is made on Alpine (`mcr.microsoft.com/dotnet/sdk:10.0-alpine` with `clang`,
  `build-base`, `zlib-dev`); linux-arm64 on an arm64 runner (`ubuntu-24.04-arm`) or by cross-compiling
  with a sysroot. Check Microsoft's current Native AOT cross-compilation documentation at the task's
  start.
- `wsl.exe`: `wsl.exe --list --quiet` writes UTF-16 LE; `wsl.exe -d <distro> --exec <program> <args>`
  runs a program without a shell, so the bootstrap starts `sh -c` itself.

### Decisions already made (do not revisit)

- **Projects.** `src/Stilion.Agent`: a console program, assembly `stilion-agent`, namespace
  `Oire.Stilion.Agent`, `net10.0`, referencing only the Engine, published for `linux-x64`,
  `linux-arm64` and `linux-musl-x64`. Native AOT if it works within the limits Phase 0 set (no patching
  other people's libraries, no hand-written trimming descriptors for them), otherwise self-contained
  single-file; record which in this plan. Its tests live in `tests/Stilion.Engine.Tests`, which
  references the Agent too.
- **The wire** (master plan): one stdin and stdout pipe, binary frames of channel number, length,
  payload. Channel 0 is JSON-RPC 2.0 (Phase 4's `JsonRpcEndpoint` with a `ChannelFraming`), its
  messages through a source-generated `ProtocolJsonContext`; channels 1 and up are raw bytes, each a
  language server's (or another process's) standard input and output, passed through without parsing.
  Remote paths stay Linux paths; nothing translates them.
- **Frames**: a 4-byte big-endian channel number, a 4-byte big-endian length, then the payload, at most
  1 MiB per frame (longer writes are split). A zero-length frame on a channel closes that direction of
  the channel. Standard error of a remote process goes on channel 0 as `process/stderr`
  notifications (logged, never shown raw).
- **One connection per machine**: an `AgentConnection` (one agent process) per WSL distribution (Phase 6:
  per SSH host), shared by every window connected to it; each window's `RemoteWorkspace` is a folder on
  that connection.
- **The connection stack is portable**: `IAgentTransport`, `AgentBootstrapper`, `AgentBinaries`,
  `AgentConnection` and `RemoteWorkspace` live in the Engine (`Oire.Stilion.Engine.Remote`), so their
  tests run on Linux too, and Phase 6 tests SSH there against a containerized sshd. Only what is
  Windows or interface goes in the app (`Oire.Stilion.Remote`): `WslTransport`, `WslDistributions`,
  `ConnectionManager`, `Reconnector`, the dialogs.
- **The bootstrap is one session** on the transport (Phase 6's SSH would ask for a password once per
  session): a short POSIX `sh` script, passed as the transport's command, that prints the machine's
  kind, says which files are missing, reads each missing file's bytes from standard input with a size
  given first, makes it executable, links the `stilion` command, then `exec`s the agent, which takes over
  the same standard input and output. Details in Technical details.
- **Where the agent binaries come from**: `agent\<rid>\stilion-agent` and `agent\<rid>\rg` beside
  `stilion.exe` (➕ Phase 2's installer, which this phase teaches to ship them, Task 13), else
  `artifacts/agent/<rid>/` and
  `artifacts/tools/ripgrep/<rid>/` above the executable during development. The publish output of the
  app stays one executable.
- **Versions**: the agent's version is the app's (one repository, one version, `X.Y.Z.N` from
  GitVersion). The agent lives in `~/.stilion/agent/<version>/`; the first channel 0 message is the
  agent's `agent/hello` with its version, and a mismatch makes the app stop it and upload again.
- **Remote deletes ask first** ("Delete X permanently? It can't be undone." Escape is No), since a
  remote has no Recycle Bin. Permission denied offers Save As, as locally.
- **The remote `stilion` command** (master plan, BusyBox style): the agent binary started as `stilion` is
  the command, the only name it has (no short form); its socket folder `~/.stilion/run/` has mode 0700; with
  no live agent it prints "Stilion isn't connected to this machine." and exits 1.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- ➕ A task that adds or changes a string the user sees translates it in every catalog in the same task
  (Phase 2's Decisions), so no catalog falls behind.
- Code changes come with tests for the new and changed behavior, success and error paths. The agent is
  tested over streams with no transport at all (in-process, on Windows and Linux), and the real Linux
  binary on the Linux runner; interface changes add `AccessibilityInfo` checks and captured
  announcements.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Never lose text: every remote failure keeps the open documents and their unsaved changes, says what
  failed in one sentence, and logs the details.
- CLAUDE.md's rules apply throughout. Before each task, read in full the `docs/architecture/` files that
  "Read first" gives for it; a task that makes one of them wrong updates it in the same change.
- When scope changes, update this plan: new tasks get a "➕" prefix,
  blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Create the Agent project and publish it for Linux

#### Files
- Create: `src/Stilion.Agent/Stilion.Agent.csproj`, `src/Stilion.Agent/Program.cs`,
  `scripts/Publish-Agent.ps1`
- Modify: `Stilion.slnx`, `tests/Stilion.Engine.Tests/Stilion.Engine.Tests.csproj` (references the
  Agent), `.github/workflows/dotnet.yml`

#### Steps
- [ ] `Stilion.Agent.csproj`: `OutputType` `Exe`, `net10.0`, `AssemblyName` `stilion-agent`,
  `PublishAot` true, `InvariantGlobalization` true, `IsAotCompatible` true, the repository's analyzer and
  warning settings, GitVersion for its version; a reference to the Engine. `Program.Main` prints its
  version with `--version` and exits; the rest comes in later tasks.
- [ ] `Publish-Agent.ps1 [-Runtime linux-x64|linux-arm64|linux-musl-x64]`: on Linux, `dotnet publish -c
  Release -r <rid> -o artifacts/agent/<rid>`; on Windows, the same inside WSL (`wsl.exe --cd <repo>
  --exec pwsh ...`, saying what's missing when WSL has no .NET SDK or `clang`). It fails on any IL or
  linker warning and on any file beside the executable but its symbols, as `Test-Publish.ps1` does, and
  runs `--version` on the result where it can.
- [ ] CI: an `agent-linux` job on `ubuntu-latest` installs `clang` and `zlib1g-dev`, publishes
  linux-x64 and runs it with `--version`; a job on `ubuntu-24.04-arm` publishes linux-arm64; a job in the
  Alpine SDK container publishes linux-musl-x64. Each uploads its binary as a workflow artifact.
- [ ] If Native AOT fails for a RID within the limits in the Decisions, publish that RID self-contained
  single-file (`PublishSingleFile`, `SelfContained`, `PublishTrimmed` only if it's clean) and record why.
- [ ] tests: `--version` prints the app's version (the Engine tests start the built agent as a process,
  on Windows through `dotnet stilion-agent.dll`, on Linux through the native binary when published)
- [ ] validation commands pass, including `./scripts/Publish-Agent.ps1` for linux-x64 in WSL

### Task 2: Frame the wire into channels

#### Files
- Create: `src/Stilion.Engine/Protocol/FrameReader.cs`, `FrameWriter.cs`, `Frame.cs`,
  `ChannelMultiplexer.cs`, `ChannelStream.cs`, `ChannelFraming.cs`
- Create: `tests/Stilion.Engine.Tests/Protocol/FrameReaderTests.cs`, `ChannelMultiplexerTests.cs`,
  `ChannelFramingTests.cs`

#### Steps
- [ ] `FrameReader` and `FrameWriter`: the frames of the Decisions on a stream; a frame over 1 MiB or a
  stream that ends inside a frame is a protocol error that closes the connection.
- [ ] `ChannelMultiplexer`: one reader loop dispatching frames to channels, one writer serializing
  frames from every channel; `OpenChannel(n)` gives a `ChannelStream` (a duplex `Stream`: writes become
  frames, reads come from that channel's incoming frames, buffered through a `Pipe`); a zero-length frame
  ends the reading side; closing the multiplexer ends every channel. A slow reader on one channel doesn't
  stop the others: each channel buffers up to 16 MiB, then the multiplexer reports an overflow on that
  channel and closes it, rather than blocking the wire.
- [ ] `ChannelFraming`: Phase 4's `IMessageFraming` on a channel, one JSON-RPC message per frame (or per
  run of frames ending with a frame shorter than 1 MiB, for messages longer than one frame).
- [ ] tests: round trips; a message split across many frames; channels interleaved; closing one channel
  leaves the others working; an overflowing channel is closed without stopping channel 0; a truncated
  stream; a JSON-RPC exchange over `ChannelFraming`
- [ ] validation commands pass, on Linux too

### Task 3: Define the agent protocol and the version handshake

#### Files
- Create: `src/Stilion.Engine/Protocol/AgentMethods.cs` (method names as constants),
  `ProtocolJsonContext.cs`, and one record per message under `src/Stilion.Engine/Protocol/Messages/`
  (see Technical details)
- Create: `tests/Stilion.Engine.Tests/Protocol/ProtocolJsonContextTests.cs`

#### Steps
- [ ] The messages of Technical details, "Channel 0 methods", as records serialized through
  `ProtocolJsonContext`; file contents as base64 strings; errors as JSON-RPC errors whose `data` carries
  a `WorkspaceError` name, so `RemoteWorkspace` throws the same `WorkspaceException` a local one would.
- [ ] `agent/hello` (agent to app, the first message): the agent's version, `uname`'s system and
  machine, the process id, and the user's home folder. `agent/shutdown` (app to agent): stop cleanly.
- [ ] tests: every message round-trips; an error with a `WorkspaceError` maps both ways; unknown fields
  are ignored (a newer agent's extra field doesn't break an older app, though versions must match to
  connect)
- [ ] validation commands pass, including the agent's publish (the context under Native AOT)

### Task 4: Serve the workspace from the agent: files and watching

#### Files
- Create: `src/Stilion.Agent/AgentHost.cs`, `src/Stilion.Agent/FileMethods.cs`,
  `src/Stilion.Agent/WatchMethods.cs`
- Modify: `src/Stilion.Agent/Program.cs` (`--stdio` runs the host on standard input and output)
- Create: `tests/Stilion.Engine.Tests/Agent/AgentHostFileTests.cs`, `AgentHostWatchTests.cs`

#### Steps
- [ ] `AgentHost.RunAsync(Stream input, Stream output, CancellationToken)`: the multiplexer, a
  `JsonRpcEndpoint` on channel 0, `agent/hello` first, then requests until `agent/shutdown` or the input
  ends. It logs to `~/.stilion/logs/agent-<pid>.log` (rolling, a few files kept) and never writes
  anything but frames to standard output.
- [ ] `FileMethods`: every file operation of `IWorkspace` through the Engine's `LocalWorkspace` on Linux
  (which keeps permissions and writes through symlinks, Phase 1), mapping exceptions to `WorkspaceError`s.
  Deletes are permanent (no Recycle Bin).
- [ ] `WatchMethods`: `watch/start` for a folder (➕ and whether it includes subfolders, as Phase 1's
  `IWorkspace.Watch(string folder, bool includeSubfolders)`) returns an id; changes go to the app as
  `watch/changes` notifications in the Engine's batches; `watch/stop`. When inotify runs out of watches,
  send one `watch/error` saying so ("This folder has too many subfolders to watch. Raise
  fs.inotify.max_user_watches."), and keep serving.
- [ ] tests (in-process, over a pair of pipes, against a temporary folder): read, write, list, create,
  rename, delete through the protocol; errors arrive as the right `WorkspaceError`; watch notifications
  arrive and stop; `agent/hello` comes first; on Linux, permissions and symlinks survive a write
- [ ] validation commands pass, on Linux too

### Task 5: Serve search, file lists and processes from the agent

#### Files
- Create: `src/Stilion.Agent/SearchMethods.cs`, `src/Stilion.Agent/ProcessMethods.cs`
- Create: `tests/Stilion.Engine.Tests/Agent/AgentHostSearchTests.cs`, `AgentHostProcessTests.cs`

#### Steps
- [ ] `SearchMethods`: `search/start` with a query and the excludes returns an id; batches go to the app
  as `search/batch` notifications and end with `search/end` (the summary); `search/cancel` stops it.
  `files/list` the same way for Quick Open. `rg` is the one beside the agent
  (`~/.stilion/agent/<version>/rg`), found by `RipgrepLocator` ➕ since it's beside the running program.
- [ ] `ProcessMethods`: `process/start` (command, arguments, folder, environment) starts the process on
  this machine, opens the next free channel for its standard input and output, and answers with the
  channel and the process id; its standard error comes as `process/stderr` notifications; its exit as
  `process/exited` with the code; `process/kill` kills its tree. The agent copies bytes between the
  process and the channel without parsing them. A missing command answers `ToolMissing`.
- [ ] tests (in-process): a search's batches and end; canceling; the file list; a process (`cat`, or the
  test executable's echo mode on Windows) echoes through its channel; its exit and its standard error
  arrive; killing it; a missing command; two processes on two channels at once
- [ ] validation commands pass, on Linux too

### Task 6: Talk to the agent from the app: `AgentConnection` and `RemoteWorkspace`

#### Files
- Create: `src/Stilion.Engine/Remote/AgentConnection.cs`, `RemoteWorkspace.cs`,
  `RemoteWorkspaceProcess.cs`, `RemoteWorkspaceWatch.cs`, `ConnectionState.cs`, `MachineIdentity.cs`
- Create: `tests/Stilion.Engine.Tests/Remote/RemoteWorkspaceTests.cs`, `AgentConnectionTests.cs`,
  `tests/Stilion.Tests/Remote/RemoteLanguageServerTests.cs`

#### Steps
- [ ] `AgentConnection`: over a transport's two streams, reads `agent/hello`, checks the version
  (a mismatch fails the connection with a "wrong version" result the bootstrap acts on, Task 7), and
  exposes the JSON-RPC endpoint and channels; its `State` (connecting, connected, lost) raises
  `StateChanged` on whatever thread noticed, and the app posts it to the GUI thread. `MachineIdentity`: the kind and name ("wsl:Ubuntu", later
  "ssh:host") that windows and the `stilion` command's routing compare.
- [ ] `RemoteWorkspace`: every `IWorkspace` member over the connection, with Linux path helpers (➕
  `Combine`, `GetParent`, `GetName`, `GetRelativePath`, `IsUnder`; `/` only, letter case counting)
  and `ToUri` from Linux paths; `Kind` `Wsl` (Phase 6 uses `Ssh`; ➕ `WorkspaceKind` has both since
  Phase 1); `DisplayName` the folder with `[WSL: Ubuntu]`; `DeleteAsync` with `RecycleBin` throws, so
  callers ask and delete permanently; every call while the connection isn't up throws
  `WorkspaceException(NotConnected)` at once, without waiting.
- [ ] `RemoteWorkspaceProcess` gives `StartProcessAsync`'s streams from the process's channel, so
  `LanguageServerManager` starts remote servers unchanged; `RemoteWorkspaceWatch` maps `watch/changes`
  onto Phase 1's `IWorkspaceWatch` (`Folder`, `IncludesSubfolders`, `Changed` with
  `WorkspaceChangesEventArgs`, disposed to stop).
- [ ] tests (Engine, on Windows and Linux), against an in-process `AgentHost` over pipes (no
  transport): every workspace operation; errors as the same `WorkspaceError`s; search and the file
  list; `NotConnected` after the pipes close; a version mismatch fails the connection. (App) a language
  server, the fake server's process mode, started through the remote workspace exchanges `initialize`
- [ ] validation commands pass

### Task 7: Bootstrap the agent in one session

#### Files
- Create: `src/Stilion.Engine/Remote/AgentBootstrapper.cs`, `Bootstrap.sh` (embedded),
  `AgentBinaries.cs`, `IAgentTransport.cs`
- Create: `tests/Stilion.Engine.Tests/Remote/AgentBootstrapperTests.cs`, `BootstrapScriptTests.cs`

#### Steps
- [ ] `Bootstrap.sh`, the script of Technical details: prints `STILION-MACHINE <uname -sm> <libc>`
  (musl found through `/lib/ld-musl-*`), then `STILION-MISSING <name>` for each of `stilion-agent` and
  `rg` absent from `~/.stilion/agent/<version>/`, then `STILION-READY`; it then reads each missing file as
  a decimal size line and that many bytes (`head -c`, or `dd` where `head -c` is missing), writes it to a
  temporary name, `chmod +x`, renames it into place; makes the `stilion` links (Task 12); and `exec`s the
  agent with `--stdio`. POSIX `sh` only, no bash; every path quoted.
- [ ] `IAgentTransport`: starts a command on the machine and gives its standard input, output and error
  (WSL in Task 8, SSH in Phase 6). `AgentBootstrapper`: runs the script through it with the version
  substituted, reads the lines, picks the binaries for the machine (`AgentBinaries`: `Linux x86_64` with
  glibc is linux-x64, with musl linux-musl-x64, `Linux aarch64` linux-arm64; anything else fails with
  "Stilion doesn't support this machine (FreeBSD amd64)."), sends the missing ones, then hands the
  streams to `AgentConnection`. A version mismatch after all deletes the agent's folder through the
  connection and bootstraps once more; a second mismatch fails.
- [ ] Standard error before the handshake is kept and shown, cut short, if the bootstrap fails ("The
  agent didn't start: sh: 1: head: not found").
- [ ] tests: (Linux only) the script under `sh` with a temporary `HOME`, fed a fake agent (a shell
  script that prints a hello frame), uploads when missing and not when present, and `exec`s it; (both
  platforms) the bootstrapper against a fake transport answering the script's lines: machine mapping,
  uploads, an unsupported machine, a failing script's standard error, a version mismatch's retry
- [ ] validation commands pass

### Task 8: Connect to WSL distributions

#### Files
- Create: `src/Stilion/Remote/WslTransport.cs`, `src/Stilion/Remote/WslDistributions.cs`
- Create: `tests/Stilion.Tests/Remote/WslDistributionsTests.cs`, `WslTransportTests.cs`

#### Steps
- [ ] `WslDistributions`: the installed distributions and the default one, from `wsl.exe --list
  --verbose` (UTF-16 LE output, the default marked with `*`), falling back to the registry
  (`HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss`, each GUID's `DistributionName`, and
  `DefaultDistribution`) when `wsl.exe` fails; none installed gives an empty list, and no WSL at all the
  same, logged.
- [ ] `WslTransport`: `wsl.exe -d <distro> --exec sh -c <script>`, no window, standard streams
  redirected, killed with its tree on disposal; a distribution that fails to start (not installed, WSL
  disabled) fails the connection with WSL's own message, first line.
- [ ] tests: parsing recorded `wsl.exe` outputs (UTF-16, several distributions, none, an error); the
  registry fallback against a fake reader; the transport against WSL when it's installed on the machine
  (a test that skips with a short timeout when it isn't, as CI's runner may not have a distribution)
- [ ] Connect to the developer's WSL by hand through a test harness: bootstrap, upload, hello; record the
  time from connecting to the hello, first time (with the upload) and later
- [ ] validation commands pass

### Task 9: The Connect dialog and remote folders

#### Files
- Create: `src/Stilion/Ui/Dialogs/ConnectDialog.cs`, `src/Stilion/Ui/Dialogs/RemoteFolderDialog.cs`,
  `src/Stilion/Remote/ConnectionManager.cs`
- Modify: `src/Stilion/Ui/MainWindow.cs` (title, status bar connection field), `CommandCatalog.cs`,
  the recent folders in settings (remote entries)
- Create: `tests/Stilion.Tests/Ui/Dialogs/ConnectDialogTests.cs`, `RemoteFolderDialogTests.cs`,
  `tests/Stilion.Tests/Remote/ConnectionManagerTests.cs`

#### Steps
- [ ] `ConnectionManager`: one `AgentConnection` per `MachineIdentity`, created on first use and shared
  by the windows on that machine, closed when the last of them closes.
- [ ] File, Connect (Ctrl+K R, if free): `ConnectDialog`, with labeled lists "WSL distributions" and
  "Recent remote folders" (and "SSH hosts", empty and hidden until Phase 6), a Connect button; Escape
  closes. While connecting, a line in the dialog says "Connecting to Ubuntu..." and the result is
  announced once ("Connected to Ubuntu." or the failure in one sentence).
- [ ] `RemoteFolderDialog` (after connecting to a distribution, or from a window already connected, File,
  Open Folder): a labeled "Folder" path field starting at the home folder, and a labeled list of its
  subfolders; Enter in the list opens that subfolder, Backspace goes up, Enter in the field goes to the
  typed path, OK opens the folder shown. The list loads through the connection.
- [ ] Opening a remote folder opens it in this window if it has no folder and no modified tabs,
  otherwise in a new window; the title is `<file> - <folder> [WSL: Ubuntu] - Stilion`; the status bar's
  connection field says "WSL: Ubuntu"; recent remote folders are kept in settings with their machine.
  ➕ The field is there, 10 wide while it was empty: give it its room in `MainWindow.FieldWidths` (100 for the English).
- [ ] tests: the dialogs' MSAA names and roles; the folder dialog's keys against a fake workspace; a
  recent remote folder reconnects and opens; two windows on one distribution share a connection; the
  announcements
- [ ] validation commands pass

### Task 10: Make the rest of the window work remotely

#### Files
- Modify: `src/Stilion/Ui/Panes/ExplorerPane.cs` (permanent delete with a question),
  `src/Stilion/Documents/DocumentService.cs`, `src/Stilion/Services/SessionService.cs` (remote windows),
  `src/Stilion/Lsp/LanguageServerManager.cs` (remote command messages), whatever else the tests find
- Create: `tests/Stilion.Tests/Remote/RemoteWindowTests.cs`

#### Steps
- [ ] The explorer on a remote folder: Delete asks "Delete X permanently? It can't be undone." (Escape is
  No); Reveal in File Explorer is hidden; Copy Path gives the Linux path.
- [ ] Opening, saving and Save As go through the remote workspace; Save As's dialog is the
  `RemoteFolderDialog` with a file name field; encodings, line endings and `.editorconfig` work as
  locally (the Engine code is the same; `.editorconfig` is read through the workspace).
- [ ] Language servers on a remote folder are the remote machine's own: the servers Stilion bundles are
  Windows programs and aren't used there. A missing one says the remote's install command ("The C#
  language server isn't installed in Ubuntu. To install it there, run: ..."), with Linux defaults where
  the commands differ.
- [ ] ➕ For a server the catalog can download (Phase 4) that has a Linux build, the remote's missing
  server notification offers Download, as locally (asked on 2026-12-20): the app downloads the build for
  the machine's kind (`uname -sm`) and checks it, as `ToolDownloader` does (➕ which learns to take another platform's
  archive), then uploads it through the connection, as the bootstrap uploads the agent, into `~/.stilion/servers/<language>/<version>/`, where
  the remote's server search looks after the user's command and before `PATH`. This works on a machine
  with no internet of its own. A server that comes with its language's tools keeps its install command
  to copy: Stilion never runs a package manager on the remote either, which may want `sudo`.
- [ ] The session restores remote windows: at start, each reconnects (with the bootstrap) and reopens its
  folder and tabs; a backup of an unsaved remote tab restores even when the connection fails, and the
  window waits for a reconnect (Task 11). ➕ Phase 1's session keeps a window's `Folder` as a local
  path (`src/Stilion/Services/Session/WindowState.cs`); a remote window adds its machine
  (`MachineIdentity`) beside it.
- [ ] tests, against an in-process agent: the explorer's delete question and permanent delete; open and
  save round trips with each encoding; Save As in the remote folder dialog; session restore of a remote
  window with an unsaved tab; ➕ a downloaded server uploaded into `~/.stilion/servers/` (from a local
  test server) and found there
- [ ] validation commands pass

### Task 11: Survive a lost connection

#### Files
- Create: `src/Stilion/Remote/Reconnector.cs`
- Modify: `src/Stilion.Engine/Remote/AgentConnection.cs`, `src/Stilion/Remote/ConnectionManager.cs`,
  `src/Stilion/Ui/MainWindow.cs`, `src/Stilion/Documents/DocumentService.cs`, `CommandCatalog.cs`,
  `src/Stilion/Documents/DiskChangeWatcher.cs`, `src/Stilion/Lsp/LanguageServerManager.cs`
- Create: `tests/Stilion.Tests/Remote/ReconnectorTests.cs`, `ConnectionLossTests.cs`

#### Steps
- [ ] The connection is lost when the transport's process exits, the wire ends, or a `ping` gets no answer
  in 10 seconds (one every 15 seconds while idle). An agent crash is the same.
- [ ] On loss: the status bar's connection field says "WSL: Ubuntu, disconnected"; it's announced once
  per window group ("Lost the connection to Ubuntu. Your changes are kept.") ➕ through a notification
  (Phase 2) for each window on that machine, with Retry Now, which tries at once, as File, Reconnect
  does; while retrying, the same notification (by its key) says when the next try is, silently (➕
  `NotificationCenter.Post` tells the user of everything it posts, so this needs a silent way beside it); open
  documents stay
  editable; Save says "Not connected, your changes are kept." and keeps the modified flag; the explorer
  keeps what it showed; searches end with the same message.
- [ ] `Reconnector`: tries after 1, 2, 5 and 10 seconds, then every 30 seconds, with the bootstrap each
  time; File, Reconnect tries at once. On success: watches start again, language servers restart and
  reopen their documents, the explorer reloads its loaded folders in place, every open document is
  checked against disk the way `DiskChangeWatcher` does (quiet reload when unchanged here, the question
  when changed on both sides), and it's announced once ("Reconnected to Ubuntu."); ➕ the notification
  is replaced by "Reconnected to Ubuntu.", which the user can dismiss. (The Notifications page itself,
  the user's idea from 2026-12-20, came in Phase 2, where updates use it too.)
- [ ] tests (in-process agent whose pipes are cut): the state, status bar, ➕ the notification with Retry
  Now and one announcement on loss;
  Save while disconnected; the retry schedule (a fake clock); reconnecting restores watches and servers
  and checks documents; a document changed on both sides asks
- [ ] validation commands pass

### Task 12: The `stilion` command inside WSL

#### Files
- Create: `src/Stilion.Agent/StilionCommand.cs`, `src/Stilion.Agent/AgentSocketServer.cs`,
  `src/Stilion.Agent/ProgramName.cs`
- Modify: `src/Stilion.Agent/Program.cs`, `src/Stilion.Engine/Remote/Bootstrap.sh` (the links),
  `src/Stilion/Services/CommandLineRouter.cs` (requests from a machine)
- Create: `tests/Stilion.Engine.Tests/Agent/StilionCommandTests.cs`, `AgentSocketServerTests.cs`,
  `tests/Stilion.Tests/Services/RemoteOpenRoutingTests.cs`

#### Steps
- [ ] `ProgramName`: the name the binary was started as, from `argv[0]` (read `/proc/self/cmdline`, since
  .NET may give the resolved path); `stilion` runs `StilionCommand`, anything else (`stilion-agent`) the
  agent.
- [ ] `AgentSocketServer`: each running agent listens on `~/.stilion/run/<pid>.sock` (a Unix domain
  socket; the folder created with mode 0700, refused if it exists with other permissions or another
  owner), removes its socket on exit, and passes each request it gets to the app as an `open/request`
  notification on channel 0 (paths, the caller's folder), answering the caller once the app has it.
- [ ] `StilionCommand`: resolves its arguments against the current folder (`file:line:column` kept as in
  the Windows command), tries each socket in `~/.stilion/run/` until one answers (removing ones whose
  agent is gone), and exits 0; with none answering, prints "Stilion isn't connected to this machine."
  to standard error and exits 1. `--help` prints usage.
- [ ] The bootstrap makes `~/.stilion/bin/stilion` a symlink to the current agent, and links it from
  `~/.local/bin` when that folder exists and has no file of that name, or a symlink of ours pointing into
  `~/.stilion/`; it never overwrites anything else and never edits shell startup files.
- [ ] The app routes `open/request` as the Windows command does, among the windows on that machine; a
  folder opens a new window on the same connection. ➕ Phase 1's `CommandLineRouter` takes the
  Windows command's hand-over (`CreateMessage`: `CommandLine.HandOverFormat`, the current folder,
  the paths, resolved by `StartupOptions.Resolve`) through `RouteAsync`; `open/request` goes through
  the same router, with the machine added, rather than a second one. Tests: the socket folder's
  mode; a request reaches the app; no agent gives exit 1 and the message; stale sockets are removed;
  the link rules (an existing file of that name is left alone); routing among two windows on one
  machine and one local window
- [ ] validation commands pass, on Linux too

### Task 13: Test the real agent on Linux, ➕ and ship it in the installer

#### Files
- Create: `tests/Stilion.Engine.Tests/Agent/PublishedAgentTests.cs`
- Modify: `.github/workflows/dotnet.yml`, ➕ `installer/stilion.iss`, `installer/Build-Installer.ps1`,
  `installer/Test-Installer.ps1`

#### Steps
- [ ] `PublishedAgentTests` (trait `PublishedAgent`, run where `artifacts/agent/<rid>/stilion-agent`
  exists): start the published binary with `--stdio` as a process, connect over its standard streams, and
  run a pass of file operations, a watch, a search with the uploaded `rg`, and a process on a channel.
- [ ] The `stilion` command end to end: with the published agent running under a temporary `HOME`,
  `stilion <file>`, started through a symlink named `stilion`, reaches the test's side of channel 0 with the resolved
  path; with no agent, it exits 1 with the message.
- [ ] CI: the `agent-linux` job runs `./scripts/Get-Ripgrep.ps1`, publishes linux-x64, then runs the
  Engine tests with the `PublishedAgent` trait. The arm64 and musl jobs run `--version` and the trait if
  the runner allows (musl in the Alpine container).
- [ ] ➕ The installer ships the agents: `agent\linux-x64\`, `agent\linux-arm64\` and
  `agent\linux-musl-x64\`, each with `stilion-agent` and `rg`. `Build-Installer.ps1` takes the agents
  from `artifacts/agent/<rid>/` (built by `Publish-Agent.ps1`, or the Linux jobs' workflow artifacts
  for the release commit, fetched with `gh run download` into `-AgentArtifacts <folder>`) and fails if
  any RID is missing, and the Linux `rg` builds from `Get-Ripgrep.ps1`; `Test-Installer.ps1` checks
  they're installed, and `installer/README.md` says so. Releases stay by hand (Phase 2): CI builds the
  agents, never the release, and the release steps in `docs/architecture/releasing.md` gain fetching
  them.
- [ ] validation commands pass, and CI's Linux jobs pass, ➕ and `./installer/Build-Installer.ps1
  -AllowDirty -AgentArtifacts <folder>` and `./installer/Test-Installer.ps1` pass

### Task 14: Update documentation

#### Steps
- [ ] README: connecting to WSL, what the agent is and where it lives on the remote
  (`~/.stilion/`), the `stilion` command inside WSL, `./scripts/Publish-Agent.ps1` and its needs (WSL with
  the .NET SDK and `clang`).
- [ ] CLAUDE.md, "Layering" and "Tests": the Agent project and its tests.
- [ ] `docs/architecture/remote.md`, new and listed in CLAUDE.md's "Where the details are": the wire
  (frames, channel 0, raw channels); one connection per machine; remote failures keep text; the
  bootstrap is one session; the `stilion` command's socket rules.
- [ ] Tick Phase 5 in `docs/plans/000-master-plan.md`, and change Phase 6 if this one changed it.
- [ ] validation commands pass

## Technical details

### Channel 0 methods

App to agent (requests unless noted): `fs/read` (path → base64 content), `fs/write` (path, base64
content), `fs/stat` (path → info or null), `fs/list` (folder → entries), `fs/createFile`,
`fs/createDirectory`, `fs/rename`, `fs/delete` (permanent); `watch/start` (folder, include
subfolders → id), `watch/stop`; `search/start` (query, excludes → id), `search/cancel`; `files/list`
(excludes → id); `process/start` (command, arguments, folder, environment → channel, process id),
`process/kill`; `ping`;
`agent/shutdown` (notification).

Agent to app (notifications): `agent/hello` (version, system, machine, process id, home), the first
message; `watch/changes` (id, changes), `watch/error`; `search/batch` (id, batch), `search/end` (id,
summary); `files/batch`, `files/end`; `process/stderr` (process id, text), `process/exited` (process id,
code); `open/request` (paths, folder) from the `stilion` command.

### The bootstrap script, in outline

```sh
set -eu
dir="$HOME/.stilion/agent/$STILION_VERSION"
libc=glibc; for f in /lib/ld-musl-*; do [ -e "$f" ] && libc=musl; done
echo "STILION-MACHINE $(uname -sm) $libc"
missing=""
for name in stilion-agent rg; do
  [ -x "$dir/$name" ] || { echo "STILION-MISSING $name"; missing="$missing $name"; }
done
echo "STILION-READY"
mkdir -p "$dir"
for name in $missing; do
  read size
  head -c "$size" > "$dir/$name.tmp"      # dd fallback where head -c is missing
  chmod +x "$dir/$name.tmp" && mv "$dir/$name.tmp" "$dir/$name"
done
# the stilion links (Task 12), then:
exec "$dir/stilion-agent" --stdio
```

The version is substituted by the app (or passed as an environment variable where the transport
allows). `read size` and `head -c` share the same standard input, so `read` must not buffer past the
size line: POSIX `read` reads byte by byte from a pipe, which is what makes this work; Task 7's Linux
tests prove it.

### Machine kinds

`Linux x86_64` with glibc: linux-x64, `rg` x86_64-unknown-linux-musl (static, runs anywhere). `Linux
x86_64` with musl: linux-musl-x64, the same `rg`. `Linux aarch64`: linux-arm64, `rg`
aarch64-unknown-linux-gnu (➕ add its archive to `src/Stilion/Tools/tools.json`, which `Get-Ripgrep.ps1` reads).
Anything else isn't supported in v1.

## Post-completion

- **Manual check with JAWS and NVDA, by the user**: connect to a WSL distribution from the Connect
  dialog, browse to a folder, edit and save, search, use a language server installed in WSL, cut the
  connection (`wsl --terminate <distro>`) and hear the loss once, edit while disconnected, reconnect,
  and use `stilion` from a WSL terminal.
- Phase 6's plan (`007-ssh.md`) was written before this phase landed: check its names against what this
  phase built, and update it before it starts.
