using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Utils;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// Updates over a server on this computer, signed with a key made for each test: what is found, what is sent for it,
/// every refusal (a wrong signature, a version that isn't newer, an address that isn't HTTPS, another size), the
/// folder the installer waits in, and that it's checked again and can't be changed as it starts.
/// </summary>
public sealed class UpdateServiceTests: IDisposable {
    /// <summary>How long a call may take before its test fails.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>How long a server that goes silent is waited for, where a test has one.</summary>
    private static readonly TimeSpan ShortSilence = TimeSpan.FromMilliseconds(300);

    private readonly SignedAppcast appcast = new();

    public void Dispose() => appcast.Dispose();

    private string AttemptFile => Path.Combine(appcast.Folders.Updates, UpdateService.AttemptFileName);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<UpdateCheckResult> Check(UpdateService service) => service.CheckAsync(Token).WaitAsync(Limit, Token);

    private static Task<DownloadedUpdate?> Download(UpdateService service, UpdateInfo update, IProgress<int>? progress = null) =>
        service.DownloadAsync(update, progress ?? new CollectingProgress(), Token).WaitAsync(Limit, Token);

    /// <summary>The check fails, and the log says <paramref name="reason"/>.</summary>
    private async Task CheckShouldBeRefused(UpdateService service, string reason) {
        (await Check(service)).Should().Be(UpdateCheckResult.Failed);
        appcast.Log.Events.Select(entry => entry.RenderMessage() + entry.Exception).Should().Contain(text => text.Contains(reason));
    }

    /// <summary>The download fails and leaves nothing on the disk.</summary>
    private async Task DownloadShouldBeRefused(UpdateInfo update, string reason) {
        (await Download(appcast.CreateService(), update)).Should().BeNull();
        appcast.Downloads.Should().BeEmpty();
        appcast.Starter.Started.Should().BeEmpty();
        appcast.Log.Events.Select(entry => entry.RenderMessage() + entry.Exception).Should().Contain(text => text.Contains(reason));
    }

    [Fact]
    public async Task ANewerVersionIsFoundWithItsNotes() {
        appcast.Publish(notes: "<description><![CDATA[## New\n\n- **Faster** starts]]></description>");

        var result = await Check(appcast.CreateService());

        result.Outcome.Should().Be(UpdateCheckOutcome.Available);
        result.Update.Should().Be(appcast.Offer() with { ReleaseNotes = "New\n\n• Faster starts" });
    }

    [Theory]
    [InlineData("de", "Deutsch")]
    [InlineData("fr", "English")]
    public async Task TheNotesAreInTheInterfaceLanguageIfTheyAreThere(string language, string expected) {
        appcast.Publish(notes: """<description>English</description><oire:notes xml:lang="de">Deutsch</oire:notes>""");

        (await Check(appcast.CreateService(language: language))).Update!.ReleaseNotes.Should().Be(expected);
    }

    // Everything the server learns, but the address the request comes from.
    [Fact]
    public async Task ARequestSaysNothingOfTheUserOrTheComputer() {
        appcast.Publish();
        var service = appcast.CreateService();

        using var downloaded = await Download(service, (await Check(service)).Update!);

        appcast.Server.Requests.Should().Equal(
            $"GET /appcast.xml HTTP/1.1\r\nHost: {appcast.Server.Authority}\r\n\r\n",
            $"GET /appcast.xml.signature HTTP/1.1\r\nHost: {appcast.Server.Authority}\r\n\r\n",
            $"GET /stilion-setup.exe HTTP/1.1\r\nHost: {appcast.Server.Authority}\r\n\r\n"
        );
    }

    [Theory]
    [InlineData(SignedAppcast.InstalledVersion)]
    [InlineData("1.0.0.32")]
    [InlineData("1.0")]
    [InlineData("0.9.9.999")]
    public async Task TheSameOrAnOlderVersionIsNoUpdate(string offered) {
        appcast.Publish(offered);

        (await Check(appcast.CreateService())).Should().Be(UpdateCheckResult.UpToDate);
    }

    [Fact]
    public async Task TheNewestOfSeveralVersionsIsTaken() {
        string Item(string version) =>
            $"""<item><enclosure url="{appcast.Server.AddressOf("/" + version)}" sparkle:version="{version}" length="5" sparkle:signature="c2ln" /></item>""";
        appcast.PublishAppcast(
            """<rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle"><channel>"""
                + Item("1.0.0.99") + Item("1.0.0.250") + Item("not a version") + Item("1.0.0.100") + "</channel></rss>");

        (await Check(appcast.CreateService())).Update!.Version.Should().Be(new Version(1, 0, 0, 250));
    }

    [Fact]
    public async Task AnAppcastWithAnothersSignatureIsRefused() {
        appcast.Publish();
        appcast.PublishSignature(appcast.Sign(Encoding.ASCII.GetBytes("another appcast")));

        await CheckShouldBeRefused(appcast.CreateService(), "isn't signed");
    }

    [Fact]
    public async Task AnAppcastSignedWithAnotherKeyIsRefused() {
        appcast.Publish();
        using SignedAppcast other = new();

        await CheckShouldBeRefused(appcast.CreateService(other.PublicKey), "isn't signed");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("c2hvcnQ=")]
    public async Task AnAppcastWithoutARealSignatureIsRefused(string signature) {
        appcast.Publish();
        appcast.PublishSignature(signature);

        await CheckShouldBeRefused(appcast.CreateService(), "isn't signed");
    }

    [Fact]
    public async Task AnAppcastWithNoSignatureBesideItIsRefused() {
        appcast.Server.Put(SignedAppcast.AppcastPath, "<rss />"u8.ToArray());

        await CheckShouldBeRefused(appcast.CreateService(), "404");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a key")]
    [InlineData("AAAA")]
    public async Task WithoutAKeyNoServerIsAsked(string key) {
        appcast.Publish();
        var service = appcast.CreateService(key);

        service.CanCheck.Should().BeFalse();
        await CheckShouldBeRefused(service, "no public key");

        appcast.Server.Requests.Should().BeEmpty();
        (await Download(service, appcast.Offer())).Should().BeNull("an installer can't be checked either");
        appcast.Downloads.Should().BeEmpty();
    }

    // NetSparkle's checker, given no key, takes one from a file of the current folder, such as an open project's.
    [Fact]
    public void AKeyInTheCurrentFolderIsNeverTaken() {
        var data = "data"u8.ToArray();
        var previous = Environment.CurrentDirectory;
        var folder = Directory.CreateDirectory(Path.Combine(appcast.Folders.Local, "project")).FullName;
        File.WriteAllText(Path.Combine(folder, "NetSparkle_Ed25519.pub"), appcast.PublicKey);
        try {
            Environment.CurrentDirectory = folder;

            UpdateService.IsSigned(data, appcast.Sign(data), appcast.PublicKey).Should().BeTrue();
            UpdateService.IsSigned(data, appcast.Sign(data), String.Empty).Should().BeFalse();
        } finally {
            Environment.CurrentDirectory = previous;
        }
    }

    [Fact]
    public async Task AnAppcastThatIsntHttpsIsNeverAskedFor() {
        appcast.Publish();

        await CheckShouldBeRefused(appcast.CreateService(isAllowed: UpdateSource.Stilion.IsAllowed), "isn't an HTTPS address");

        appcast.Server.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://stilion.oire.dev/setup.exe", true)]
    [InlineData("http://stilion.oire.dev/setup.exe", false)]
    [InlineData("ftp://stilion.oire.dev/setup.exe", false)]
    [InlineData("file:///C:/setup.exe", false)]
    public void OnlyHttpsIsAllowed(string address, bool isAllowed) =>
        UpdateSource.Stilion.IsAllowed(new Uri(address)).Should().Be(isAllowed);

    // The appcast's own address is allowed here, as Stilion's HTTPS one is.
    [Theory]
    [InlineData("http://127.0.0.1:9/setup.exe")]
    [InlineData("file:///C:/setup.exe")]
    [InlineData("setup.exe")]
    [InlineData("")]
    public async Task AnInstallerThatIsntAtAnAllowedAddressIsRefused(string address) {
        appcast.Publish(address: address);

        await CheckShouldBeRefused(appcast.CreateService(), "its address isn't HTTPS");
    }

    [Fact]
    public async Task ARedirectionIsFollowedToAnAllowedAddressAlone() {
        appcast.Publish();
        using UpdateServer other = new();
        other.Put("/setup.exe", appcast.Installer);
        appcast.Server.Redirect("/moved", SignedAppcast.InstallerPath);
        appcast.Server.Redirect("/away", other.AddressOf("/setup.exe").AbsoluteUri);
        appcast.Server.Redirect("/round", "/round");
        var service = appcast.CreateService();

        using (var downloaded = await Download(service, appcast.Offer(path: "/moved"))) {
            downloaded.Should().NotBeNull();
        }

        await DownloadShouldBeRefused(appcast.Offer(path: "/away"), "isn't an HTTPS address");
        other.Requests.Should().BeEmpty();
        await DownloadShouldBeRefused(appcast.Offer(path: "/round"), "without end");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAppcastTooLargeToBeOneIsRefused(bool saysLength) {
        appcast.Server.Put(SignedAppcast.AppcastPath, new byte[UpdateService.MaximumAppcastSize + 1], saysLength);

        await CheckShouldBeRefused(appcast.CreateService(), "larger than");
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData(null, "")]
    public async Task AnUpdateWithoutASizeOrASignatureIsRefused(string? size, string? signature) {
        appcast.Publish(size: size, signature: signature);

        await CheckShouldBeRefused(appcast.CreateService(), "no size or no signature");
    }

    [Theory]
    [InlineData("this isn't XML")]
    [InlineData("<rss><channel /></rss>")]
    public async Task ASignedAppcastWithNothingInItFailsTheCheck(string text) {
        appcast.PublishAppcast(text);

        (await Check(appcast.CreateService())).Should().Be(UpdateCheckResult.Failed);
    }

    // Not "up to date": the copy would stay as it is for ever, without a word.
    [Theory]
    [InlineData("unknown")]
    [InlineData("1.0.0.33-beta")]
    [InlineData("")]
    public async Task AVersionOfThisCopyThatCantBeReadFailsTheCheck(string version) {
        appcast.Publish();

        await CheckShouldBeRefused(appcast.CreateService(installedVersion: version), "can't be compared");

        appcast.Server.Requests.Should().BeEmpty();
    }

    [Fact]
    public void ThisCopysOwnVersionCanBeCompared() {
        var version = Version.Parse(UpdateSource.Stilion.InstalledVersion);

        version.Build.Should().BeGreaterThanOrEqualTo(0);
        version.Revision.Should().BeGreaterThanOrEqualTo(0, "every version has four parts");
    }

    [Fact]
    public async Task AVersionForAnotherSystemIsNone() {
        string Item(string version, string system) =>
            $"""<item><enclosure url="{appcast.Server.AddressOf("/" + version)}" sparkle:version="{version}" sparkle:os="{system}" length="5" sparkle:signature="c2ln" /></item>""";
        appcast.PublishAppcast(
            """<rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle"><channel>"""
                + Item("1.0.0.300", "macos") + Item("1.0.0.250", "windows") + Item("1.0.0.400", "linux") + "</channel></rss>");

        (await Check(appcast.CreateService())).Update!.Version.Should().Be(new Version(1, 0, 0, 250));
    }

    // The server took the request and says no more.
    [Fact]
    public async Task AServerThatGoesSilentFailsTheCheck() {
        appcast.Server.Stall(SignedAppcast.AppcastPath, 1000, "<rss"u8.ToArray());

        await CheckShouldBeRefused(appcast.CreateService(silenceLimit: ShortSilence), "stopped answering");
    }

    // A byte now and then: the server is never silent, and a check would wait for it for ever.
    [Theory]
    [InlineData(SignedAppcast.AppcastPath)]
    [InlineData(SignedAppcast.AppcastPath + UpdateService.SignatureSuffix)]
    public async Task AServerThatTricklesFailsTheCheckOnceItsTimeIsUp(string path) {
        appcast.Publish();
        appcast.Server.Trickle(path, new byte[200], 1, TimeSpan.FromMilliseconds(100));

        await CheckShouldBeRefused(appcast.CreateService(checkLimit: ShortSilence), "took longer than");
    }

    // The same server is only a slow line for the installer: the user sees how far it is, and may cancel it.
    [Fact]
    public async Task ASlowDownloadMayTakeLongerThanACheck() {
        appcast.Publish();
        appcast.Server.Trickle(SignedAppcast.InstallerPath, appcast.Installer, 50_000, TimeSpan.FromMilliseconds(100));
        var service = appcast.CreateService(checkLimit: ShortSilence);
        var watch = Stopwatch.StartNew();

        using var downloaded = await Download(service, appcast.Offer());

        downloaded.Should().NotBeNull();
        watch.Elapsed.Should().BeGreaterThan(ShortSilence);
    }

    [Fact]
    public async Task ACheckCanBeCanceled() {
        appcast.Server.Stall(SignedAppcast.AppcastPath, 1000, "<rss"u8.ToArray());
        using CancellationTokenSource canceling = new();
        var checking = appcast.CreateService().CheckAsync(canceling.Token);

        await canceling.CancelAsync();

        await FluentActions.Awaiting(() => checking.WaitAsync(Limit, Token)).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task AServerThatGoesSilentFailsTheDownloadAndLeavesNothing() {
        appcast.Server.Stall(SignedAppcast.InstallerPath, appcast.Installer.Length, appcast.Installer[..100_000]);

        (await Download(appcast.CreateService(silenceLimit: ShortSilence), appcast.Offer())).Should().BeNull();

        appcast.Downloads.Should().BeEmpty();
        appcast.Log.Events.Should().Contain(entry => entry.Exception is TimeoutException);
    }

    [Fact]
    public async Task TheInstallerIsDownloadedIntoAFolderOfTheUsersOwn() {
        appcast.Publish();
        CollectingProgress progress = new();

        using var downloaded = await Download(appcast.CreateService(), appcast.Offer(), progress);

        Path.GetFileName(downloaded!.FilePath).Should().Be("stilion-v1.0.0.250-setup.exe");
        File.ReadAllBytes(downloaded.FilePath).Should().Equal(appcast.Installer);
        progress.Percents.Should().OnlyHaveUniqueItems().And.BeInAscendingOrder();
        progress.Percents[^1].Should().Be(100);

        var folder = Path.GetDirectoryName(downloaded.FilePath)!;
        appcast.Downloads.Should().Equal(folder);
        var security = new DirectoryInfo(folder).GetAccessControl();
        security.AreAccessRulesProtected.Should().BeTrue("nothing comes from the folder it's in");
        using var identity = WindowsIdentity.GetCurrent();
        security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Select(rule => rule.IdentityReference)
            .Should().BeEquivalentTo([
                identity.User!,
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            ]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileLargerThanTheAppcastSaysIsRefused(bool saysLength) {
        appcast.Server.Put(SignedAppcast.InstallerPath, appcast.Installer, saysLength);

        await DownloadShouldBeRefused(appcast.Offer(size: appcast.Installer.Length - 1), "larger than");
    }

    [Fact]
    public async Task AFileSmallerThanTheAppcastSaysIsRefused() {
        appcast.Server.Put(SignedAppcast.InstallerPath, appcast.Installer);

        await DownloadShouldBeRefused(appcast.Offer(size: appcast.Installer.Length + 1), "not the");
    }

    [Fact]
    public async Task AnInstallerThatIsntTheOneSignedIsRefused() {
        appcast.Publish();

        await DownloadShouldBeRefused(appcast.Offer(signature: appcast.Sign("another"u8.ToArray())), "isn't signed");
    }

    // The appcast's own signature is right: someone signed the installer alone with a key of theirs.
    [Fact]
    public async Task AnInstallerSignedWithAnotherKeyIsRefused() {
        using SignedAppcast other = new();
        appcast.Publish(signature: other.Sign(appcast.Installer));
        var offer = (await Check(appcast.CreateService())).Update!;

        await DownloadShouldBeRefused(offer, "isn't signed");
    }

    [Fact]
    public async Task AnInstallerThatIsntThereIsNoUpdate() => await DownloadShouldBeRefused(appcast.Offer(), "404");

    [Theory]
    [InlineData(SignedAppcast.InstalledVersion)]
    [InlineData("1.0.0.32")]
    public async Task AVersionThatIsntNewerIsNeitherDownloadedNorInstalled(string version) {
        appcast.Publish();
        await DownloadShouldBeRefused(appcast.Offer(version), "isn't newer");
        appcast.Server.Requests.Should().BeEmpty();

        var older = appcast.CreateService(installedVersion: "0.1.0.0");
        var downloaded = await Download(older, appcast.Offer(version));

        (await appcast.CreateService().InstallAsync(downloaded!)).Should().BeFalse("its signature is good, but it's old");
        appcast.Starter.Started.Should().BeEmpty();
        appcast.Downloads.Should().BeEmpty();
    }

    [Fact]
    public async Task ACanceledDownloadLeavesNothing() {
        appcast.Server.Stall(SignedAppcast.InstallerPath, appcast.Installer.Length, appcast.Installer[..100_000]);
        using CancellationTokenSource source = new();
        CollectingProgress progress = new();

        var download = appcast.CreateService().DownloadAsync(appcast.Offer(), progress, source.Token);
        while (progress.Percents.Count == 0) {
            await Task.Delay(10, Token);
        }

        appcast.Downloads.Should().ContainSingle();
        await source.CancelAsync();

        await FluentActions.Awaiting(() => download.WaitAsync(Limit, Token)).Should().ThrowAsync<OperationCanceledException>();
        appcast.Downloads.Should().BeEmpty();
    }

    // Between the check and the start, and while it runs.
    [Fact]
    public async Task NobodyCanChangeTheInstallerOnceItsChecked() {
        appcast.Publish();
        var service = appcast.CreateService();
        var downloaded = await Download(service, appcast.Offer());
        var folder = Path.GetDirectoryName(downloaded!.FilePath)!;

        void TryToChangeIt(string path) {
            FluentActions.Invoking(() => File.WriteAllText(path, "another")).Should().Throw<IOException>();
            FluentActions.Invoking(() => File.Delete(path)).Should().Throw<IOException>();
            FluentActions.Invoking(() => File.Move(path, path + ".old")).Should().Throw<IOException>();
            FluentActions.Invoking(() => Directory.Move(folder, folder + "-old")).Should().Throw<IOException>();
        }

        TryToChangeIt(downloaded.FilePath);
        appcast.Starter.Starting = TryToChangeIt;

        (await service.InstallAsync(downloaded)).Should().BeTrue();

        appcast.Starter.Started.Should().Equal(downloaded.FilePath);
        TryToChangeIt(downloaded.FilePath);
        File.ReadAllBytes(downloaded.FilePath).Should().Equal(appcast.Installer);
        downloaded.Dispose();
    }

    // What the lock above prevents, as if it hadn't: the check before the start is a real one.
    [Theory]
    [InlineData("Not a program, and another one.")]
    [InlineData(null)]
    public async Task AnInstallerChangedSinceItWasDownloadedIsntStarted(string? text) {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(appcast.Folders.Updates, "changed")).FullName, "setup.exe");
        var changed = appcast.Installer.ToArray();
        changed[^1]++;
        File.WriteAllBytes(path, text is null ? changed : Encoding.ASCII.GetBytes(text));

        (await appcast.CreateService().InstallAsync(new DownloadedUpdate(appcast.Offer(), path))).Should().BeFalse();

        appcast.Starter.Started.Should().BeEmpty();
        appcast.Downloads.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnInstallerThatDoesntStartIsDeleted(bool throws) {
        appcast.Publish();
        var service = appcast.CreateService();
        appcast.Starter.Works = false;
        if (throws) {
            appcast.Starter.Starting = static _ => throw new InvalidOperationException("It broke.");
        }

        (await service.InstallAsync((await Download(service, appcast.Offer()))!)).Should().BeFalse();

        appcast.Starter.Started.Should().ContainSingle();
        appcast.Downloads.Should().BeEmpty();
        service.TakeLastAttempt().Should().BeNull("Stilion never closed for it");
    }

    // The installer opens Stilion again either way: only the version it opens says how it went.
    [Theory]
    [InlineData(SignedAppcast.InstalledVersion, false)]
    [InlineData(SignedAppcast.NewerVersion, true)]
    [InlineData("1.0.0.300", true)]
    public async Task TheNextStartKnowsHowAnUpdateEnded(string versionAfterwards, bool isInstalled) {
        appcast.Publish();
        var service = appcast.CreateService();
        appcast.Starter.Starting = _ => File.ReadAllText(AttemptFile).Should().Be(SignedAppcast.NewerVersion, "Stilion closes as soon as it's ready");
        var downloaded = await Download(service, appcast.Offer());
        (await service.InstallAsync(downloaded!)).Should().BeTrue();

        var next = appcast.CreateService(installedVersion: versionAfterwards);

        next.TakeLastAttempt().Should().Be(new UpdateAttempt(new Version(1, 0, 0, 250), isInstalled));
        next.TakeLastAttempt().Should().BeNull("it's told once");
        downloaded!.Dispose();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a version")]
    public void WithNoVersionKeptThereWasNoUpdate(string? text) {
        if (text is not null) {
            File.WriteAllText(AttemptFile, text);
        }

        appcast.CreateService().TakeLastAttempt().Should().BeNull();

        File.Exists(AttemptFile).Should().BeFalse();
    }

    [Fact]
    public async Task TheInstallerKeepsALogBesideStilionsAndThatOfTheUpdateBeforeGoes() {
        appcast.Publish();
        var old = Path.Combine(appcast.Folders.Logs, "update-1.0.0.200.log");
        var own = Path.Combine(appcast.Folders.Logs, "stilion-20261223.log");
        File.WriteAllText(old, "old");
        File.WriteAllText(own, "own");
        var service = appcast.CreateService();

        var downloaded = await Download(service, appcast.Offer());
        await service.InstallAsync(downloaded!);

        appcast.Starter.LogPath.Should().Be(Path.Combine(appcast.Folders.Logs, "update-1.0.0.250.log"));
        File.Exists(old).Should().BeFalse();
        File.Exists(own).Should().BeTrue();
        downloaded!.Dispose();
    }

    [Fact]
    public void TheInstallersOfEarlierUpdatesAreDeletedAndNothingElse() {
        Directory.CreateDirectory(Path.Combine(appcast.Folders.Updates, "old"));
        File.WriteAllText(Path.Combine(appcast.Folders.Updates, "old", "setup.exe"), "old");
        var kept = Path.Combine(appcast.Folders.Updates, UpdateScheduler.LastCheckFileName);
        File.WriteAllText(kept, "kept");

        appcast.CreateService().DeleteOldDownloads();

        appcast.Downloads.Should().BeEmpty();
        File.Exists(kept).Should().BeTrue();
    }

    [Fact]
    public void AFolderThatIsThereAlreadyIsNeverTakenForAPrivateOne() =>
        FluentActions.Invoking(() => PrivateFolder.Create(appcast.Folders.Updates)).Should().Throw<IOException>();

    [Fact]
    public void TheAppcastIsOnOiresServerOverHttps() {
        UpdateSource.Stilion.AppcastAddress.Scheme.Should().Be(Uri.UriSchemeHttps);
        UpdateSource.Stilion.AppcastAddress.Host.Should().EndWith(".oire.dev");
    }

    [Fact]
    public void TheAppHasAKeyToCheckUpdatesWith() => UpdateService.IsPublicKey(App.UpdatePublicKey).Should().BeTrue();
}
