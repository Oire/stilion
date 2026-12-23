# Updates

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

Stilion finds a newer version in an appcast, NetSparkle's format, at `App.AppcastUrl`, and its installer updates
it. The appcast and the installers are signed with one Ed25519 key, whose public half is `App.UpdatePublicKey`;
`docs/architecture/releasing.md` says where the private half is, and how the appcast is made. Every Stilion that isn't
run apart asks that address, a build started from the source too. Without a public key no server would be asked
anything, and every check would fail.

- **What is refused** (`UpdateService`), each with a test in `UpdateServiceTests`: an appcast without the right
  signature, before anything in it is read; a version that isn't newer, whatever its signature; an address that isn't
  HTTPS, redirections included; a file of another size than the appcast says, stopped as it passes that size; an
  installer without the right signature. Never relax one, nor add a way around it for trials: tests allow their own
  server through `UpdateSource.IsAllowed`.
- **The installer's file** goes into a new folder that only the user, the system and administrators can open
  (`PrivateFolder`), under `%LOCALAPPDATA%\Oire\Stilion\updates`. `DownloadedUpdate` holds it open from before its
  first check until Stilion has closed, so nothing can change it between that check, the one just before it starts, and
  the installer asking for administrator rights.
- **What a request says**: GET, the address and the host, no more. No User-Agent, version, language or cookie goes with
  it (`ARequestSaysNothingOfTheUserOrTheComputer`).
- **NetSparkle** gives the appcast's format and the signatures, not its `SparkleUpdater`, which downloads files of
  any size and starts the installer from a script once the app has closed: a user who then refused Windows'
  question would be left without Stilion. Its `Ed25519Checker` always gets a checked key and `publicKeyFile: null`, or
  it would take a key file from the current folder.
- **The background check** (`UpdateScheduler`) first comes 30 seconds after every window is back, then once a day; the
  time of the last one that worked is in `updates\last-check.txt`, and a failed one is tried again after four hours. What
  it finds is a notification, posted again only once the user dismissed it, and never for the version in
  `updates.skippedVersion`. Only the copy that keeps the session looks for updates in the background, and a check run or
  a copy run with `--instance` has no `UpdateController` at all.
- **The way out** (`UpdateController`): the session and every backup are written first, and the installer isn't started
  when that fails. Then the installer starts, and Stilion closes, through `SessionService.ExitAllAsync`, only once the
  installer says that it's ready. A refusal, or any other end of it, leaves Stilion open as it was.
- **The installer and Stilion** (`InstallerStarter`, `PrepareToInstall` and `DeinitializeSetup` in
  `installer/stilion.iss`). The installer asks Windows for administrator rights itself: started with them from
  Stilion, it could only start Stilion again with them too. Stilion holds the mutex `App.UpdatingMutex` until its process
  ends, and the installer waits for that; the installer makes `App.InstallerMutex` once it's ready. It opens Stilion again
  whether or not it could install. `/SILENT` shows its progress, so the time without Stilion isn't silent.
- **The dialog** (`UpdateDialog`) never moves the focus. While it downloads, Install stays available and says how much has
  arrived, since a disabled button that has the focus leaves the user nowhere.
- **No test starts an installer** or asks a server outside this computer: `FakeInstallerStarter`, `FakeUpdateService`,
  and `UpdateServer`, which listens on the loopback address alone.
