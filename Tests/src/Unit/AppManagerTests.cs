namespace Markwardt.Portal.Tests.Unit;

public sealed class AppManagerTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<IAppStore> apps = new();
    private readonly Mock<IReleaseSource> releases = new();
    private readonly Mock<IAppPackage> package = new();
    private readonly Mock<IAppRunner> runner = new();
    private readonly Mock<IAppClients> clients = new();
    private readonly Mock<IHealthProbe> probe = new();
    private readonly List<AppRecord> saved = [];
    private readonly List<AppLaunch> launched = [];
    private readonly AppFolders folders;
    private readonly AppManager manager;

    public AppManagerTests()
    {
        PortalConfig config = Make.Config(folder.Path);
        folders = new(config);
        apps.Setup(a => a.Save(It.IsAny<AppRecord>(), It.IsAny<CancellationToken>())).Callback<AppRecord, CancellationToken>((app, _) => saved.Add(app));
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        apps.Setup(a => a.Settings(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>());
        runner.Setup(r => r.Start(It.IsAny<AppLaunch>(), It.IsAny<CancellationToken>())).Callback<AppLaunch, CancellationToken>((launch, _) => launched.Add(launch));
        probe.Setup(p => p.Wait("notes", It.IsAny<CancellationToken>())).ReturnsAsync(new HealthReport { Sdk = "0.1.0", Protocol = 1 });
        package.Setup(p => p.Dotnet).Returns("dotnet");
        package.Setup(p => p.Fetch(It.IsAny<ReleaseInfo>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<ReleaseInfo, string, CancellationToken>((_, target, _) =>
            {
                Directory.CreateDirectory(target);
                return Task.FromResult(Make.Manifest("notes", "edit"));
            });
        manager = new(apps.Object, releases.Object, package.Object, runner.Object, clients.Object, probe.Object, folders, config, NullLogger<AppManager>.Instance);
    }

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task AddingInstallsTheNewestReleaseAndStartsIt()
    {
        Release("1.0.0");

        Assert.Equal("notes", await manager.Add("owner/name", " Notes "));

        Assert.True(Directory.Exists(folders.Release("notes", "1.0.0")));
        Assert.Equal("notes", saved[^1].Subdomain);
        Assert.Equal("0.1.0", saved[^1].SdkVersion);
        Assert.Null(saved[^1].Error);
        Assert.Equal(folders.Data("notes"), launched[0].Variables["PORTAL_DATA"]);
        Assert.Equal(folders.Socket("notes"), launched[0].Variables["PORTAL_SOCKET"]);
    }

    [Theory]
    [InlineData("portal")]
    [InlineData("taken")]
    [InlineData("not valid")]
    public async Task ASubdomainIsUsedOnce(string subdomain)
    {
        apps.Setup(a => a.FindBySubdomain("taken", It.IsAny<CancellationToken>())).ReturnsAsync(Make.App("other"));
        Release("1.0.0");

        await Assert.ThrowsAsync<PortalException>(() => manager.Add("owner/name", subdomain));
        package.Verify(p => p.Fetch(It.IsAny<ReleaseInfo>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnAppIsInstalledOnce()
    {
        Installed();
        Release("1.0.0");

        await Assert.ThrowsAsync<PortalException>(() => manager.Add("owner/name", "again"));
    }

    [Fact]
    public async Task UpdatingKeepsOneEarlierVersion()
    {
        Installed(Make.App(version: "1.1.0") with { PreviousVersion = "1.0.0" });
        Directory.CreateDirectory(folders.Release("notes", "1.0.0"));
        Directory.CreateDirectory(folders.Release("notes", "1.1.0"));
        Release("1.2.0");

        await manager.Update("notes");

        Assert.Equal("1.2.0", saved[^1].Version);
        Assert.Equal("1.1.0", saved[^1].PreviousVersion);
        Assert.False(Directory.Exists(folders.Release("notes", "1.0.0")));
        Assert.True(Directory.Exists(folders.Release("notes", "1.1.0")));
        apps.Verify(a => a.KeepGrants("notes", It.Is<IReadOnlyCollection<string>>(permissions => permissions.Contains("edit")), It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task AVersionThatDoesNotStartIsTakenBack()
    {
        Installed();
        Release("2.0.0");
        probe.SetupSequence(p => p.Wait("notes", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PortalException("It ended while starting."))
            .ReturnsAsync(new HealthReport { Sdk = "0.1.0", Protocol = 1 });

        PortalException failure = await Assert.ThrowsAsync<PortalException>(() => manager.Update("notes"));

        Assert.Contains("1.0.0 was restored", failure.Message);
        Assert.Equal("1.0.0", saved[^1].Version);
        Assert.Equal("2.0.0", saved[^1].LatestVersion);
        Assert.Contains("It ended", saved[^1].Error);
        Assert.Equal(folders.Release("notes", "1.0.0"), launched[^1].Folder);
        Assert.False(Directory.Exists(folders.Release("notes", "2.0.0")));
    }

    [Fact]
    public async Task UpdatingWithoutANewerReleaseSaysSo()
    {
        Installed();
        Release("1.0.0");

        await Assert.ThrowsAsync<PortalException>(() => manager.Update("notes"));
        Assert.Empty(launched);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task DeletingKeepsTheDataUnlessAsked(bool purge, bool kept)
    {
        Installed();
        Directory.CreateDirectory(folders.Data("notes"));
        Directory.CreateDirectory(folders.Release("notes", "1.0.0"));

        await manager.Delete("notes", purge);

        Assert.Equal(kept, Directory.Exists(folders.Data("notes")));
        Assert.False(Directory.Exists(folders.Releases("notes")));
        runner.Verify(r => r.Remove("notes", It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task OnlyDeclaredSettingsAreSaved()
    {
        AppRecord app = Make.App() with { Manifest = Make.Manifest() with { Settings = [new ManifestSetting { Id = "greeting", Name = "Greeting", Default = "Hello" }] } };
        Installed(app);
        Directory.CreateDirectory(folders.Root("notes"));

        await manager.SaveSettings("notes", new Dictionary<string, string?> { ["greeting"] = "Hi", ["other"] = "x" });

        apps.Verify(a => a.SetSetting("notes", "greeting", "Hi", It.IsAny<CancellationToken>()));
        apps.Verify(a => a.SetSetting("notes", "other", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains("Hello", await File.ReadAllTextAsync(folders.Settings("notes")));
    }

    [Fact]
    public async Task AStoppedAppStaysStopped()
    {
        Installed();

        await manager.Stop("notes");

        Assert.False(saved[^1].IsEnabled);
        runner.Verify(r => r.Stop("notes", It.IsAny<CancellationToken>()));
        await manager.Start("notes");
        Assert.True(saved[^1].IsEnabled);
    }

    [Fact]
    public async Task ReconcilingStartsWhatShouldRun()
    {
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([Make.App(), Make.App("off") with { IsEnabled = false }]);
        apps.Setup(a => a.Find("notes", It.IsAny<CancellationToken>())).ReturnsAsync(Make.App());
        runner.Setup(r => r.State("notes", It.IsAny<CancellationToken>())).ReturnsAsync(AppState.Stopped);

        await manager.Reconcile();

        Assert.Equal("notes", Assert.Single(launched).Id);
        runner.Verify(r => r.Stop("off", It.IsAny<CancellationToken>()));
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("Notes", "notes@example.test")]
    public async Task TheMailSenderCanBeSet(string name, string? address)
    {
        Installed();

        await manager.SetSender("notes", name, address);

        Assert.Equal(address, saved[^1].SenderAddress);
        await Assert.ThrowsAsync<PortalException>(() => manager.SetSender("notes", name, "nonsense"));
    }

    [Fact]
    public async Task LargeLogsAreTrimmed()
    {
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([Make.App()]);
        Directory.CreateDirectory(folders.Root("notes"));
        Assert.Empty(await manager.Log("notes"));
        await File.WriteAllTextAsync(folders.Log("notes"), new string('x', 6 * 1024 * 1024));
        Assert.Equal(64 * 1024, (await manager.Log("notes")).Length);

        await manager.TrimLogs();

        Assert.Equal(0, new FileInfo(folders.Log("notes")).Length);
        Assert.True(File.Exists($"{folders.Log("notes")}.1"));
    }

    private void Installed(AppRecord? app = null)
        => apps.Setup(a => a.Find("notes", It.IsAny<CancellationToken>())).ReturnsAsync(app ?? Make.App());

    private void Release(string version)
        => releases.Setup(r => r.Latest("owner/name", It.IsAny<CancellationToken>())).ReturnsAsync(new ReleaseInfo { Version = version });
}
