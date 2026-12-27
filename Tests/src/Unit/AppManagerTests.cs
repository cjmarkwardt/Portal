namespace Markwardt.Portal.Tests.Unit;

public sealed class AppManagerTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<IAppStore> apps = new();
    private readonly Mock<IReleaseSource> releases = new();
    private readonly Mock<IModulePackage> package = new();
    private readonly Mock<IBundle> bundle = new();
    private readonly Mock<IModuleFile> files = new();
    private readonly Mock<IModuleHost> host = new();
    private readonly Mock<IModuleCheck> check = new();
    private readonly Mock<ICrashLog> crashes = new();
    private readonly Mock<IPortalUpdater> updater = new();
    private readonly List<AppRecord> saved = [];
    private readonly List<AppRecord> started = [];
    private readonly AppFolders folders;
    private readonly AppManager manager;

    public AppManagerTests()
    {
        PortalConfig config = Make.Config(folder.Path);
        folders = new(config);
        apps.Setup(a => a.Save(It.IsAny<AppRecord>(), It.IsAny<CancellationToken>())).Callback<AppRecord, CancellationToken>((app, _) => saved.Add(app));
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        apps.Setup(a => a.Settings(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>());
        host.Setup(h => h.Start(It.IsAny<AppRecord>(), It.IsAny<CancellationToken>())).Callback<AppRecord, CancellationToken>((app, _) => started.Add(app));
        check.Setup(c => c.Run(It.IsAny<IReadOnlyList<ModuleToCheck>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        updater.Setup(u => u.Version).Returns("1.0.0");
        bundle.Setup(b => b.Modules(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        package.Setup(p => p.Fetch(It.IsAny<ReleaseInfo>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<ReleaseInfo, string, string, CancellationToken>((_, _, target, _) =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, "module");
                return Task.FromResult(Make.Module(Make.Manifest("notes", "edit")));
            });
        files.Setup(f => f.Read(It.IsAny<string>())).Returns(Make.Module(Make.Manifest("notes", "edit")));
        manager = new(apps.Object, releases.Object, package.Object, bundle.Object, files.Object, host.Object, check.Object, crashes.Object, updater.Object, folders, config, NullLogger<AppManager>.Instance);
    }

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task AddingInstallsTheNewestReleaseAndStartsIt()
    {
        Release("1.0.0");

        Assert.Equal("notes", await manager.Add("owner/name", " Notes "));

        Assert.True(File.Exists(folders.Module("notes", "1.0.0")));
        Assert.Equal("notes", saved[^1].Subdomain);
        Assert.Equal("1.0.0", saved[^1].LibraryVersion);
        Assert.Null(saved[^1].Error);
        Assert.Equal("notes", Assert.Single(started).Id);
    }

    [Fact]
    public async Task AReleaseAddressIsKeptWithItsToken()
    {
        Release("1.0.0", "https://dev.example.test/api/releases/s/p", "secret");

        await manager.Add(" https://dev.example.test/api/releases/s/p/latest ", "notes", " secret ");

        Assert.Equal(("https://dev.example.test/api/releases/s/p", "secret"), (saved[^1].Repository, saved[^1].SourceToken));
        await Assert.ThrowsAsync<PortalException>(() => manager.Add("https://dev.example.test/api/releases/s/p", "other", "two words"));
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
        package.Verify(p => p.Fetch(It.IsAny<ReleaseInfo>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnAppIsInstalledOnce()
    {
        Installed();
        Release("1.0.0");

        await Assert.ThrowsAsync<PortalException>(() => manager.Add("owner/name", "again"));
    }

    [Fact]
    public async Task AModuleNeedsAPortalAsNewAsItsLibrary()
    {
        package.Setup(p => p.Fetch(It.IsAny<ReleaseInfo>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Make.Module(library: "1.1.0"));
        Release("1.0.0");

        PortalException refused = await Assert.ThrowsAsync<PortalException>(() => manager.Add("owner/name", "notes"));

        Assert.Contains("needs portal 1.1.0", refused.Message);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task AnUpdateIsOnlyQueued()
    {
        Installed(Make.App() with { PendingVersion = "1.1.0" });
        Directory.CreateDirectory(folders.Release("notes", "1.1.0"));
        Release("1.2.0");

        await manager.Queue("notes");

        Assert.Equal(("1.0.0", "1.2.0"), (saved[^1].Version, saved[^1].PendingVersion));
        Assert.True(File.Exists(folders.Module("notes", "1.2.0")));
        Assert.False(Directory.Exists(folders.Release("notes", "1.1.0")));
        Assert.Empty(started);
    }

    [Fact]
    public async Task AnUpdateThatDoesNotLoadIsNotQueued()
    {
        Installed();
        Release("2.0.0");
        check.Setup(c => c.Run(It.IsAny<IReadOnlyList<ModuleToCheck>>(), null, It.IsAny<CancellationToken>())).ReturnsAsync([new ModuleProblem { Id = "notes", Error = "Broken." }]);

        PortalException refused = await Assert.ThrowsAsync<PortalException>(() => manager.Queue("notes"));

        Assert.Contains("Broken.", refused.Message);
        Assert.Empty(saved);
        Assert.False(Directory.Exists(folders.Release("notes", "2.0.0")));
    }

    [Theory]
    [InlineData("1.0.0", null)]
    [InlineData("1.1.0", "1.1.0")]
    public async Task OnlyWhatIsNewAndNotYetQueuedIsQueued(string release, string? pending)
    {
        Installed(Make.App() with { PendingVersion = pending });
        Release(release);

        await Assert.ThrowsAsync<PortalException>(() => manager.Queue("notes"));
        package.Verify(p => p.Fetch(It.IsAny<ReleaseInfo>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AQueuedUpdateCanBeDropped()
    {
        Installed(Make.App() with { PendingVersion = "1.1.0" });
        Directory.CreateDirectory(folders.Release("notes", "1.1.0"));

        await manager.Cancel("notes");

        Assert.Null(saved[^1].PendingVersion);
        Assert.False(Directory.Exists(folders.Release("notes", "1.1.0")));
    }

    [Fact]
    public async Task StartingPutsQueuedUpdatesInPlaceAndKeepsOneEarlierVersion()
    {
        Installed(Make.App(version: "1.1.0") with { PreviousVersion = "1.0.0", PendingVersion = "1.2.0" });
        foreach (string version in (string[])["1.0.0", "1.1.0", "1.2.0"])
        {
            Directory.CreateDirectory(folders.Release("notes", version));
        }

        await manager.StartAll();

        Assert.True(manager.Ready.IsCompleted);
        Assert.Equal(("1.2.0", "1.1.0", null), (saved[^1].Version, saved[^1].PreviousVersion, saved[^1].PendingVersion));
        Assert.False(Directory.Exists(folders.Release("notes", "1.0.0")));
        Assert.True(Directory.Exists(folders.Release("notes", "1.1.0")));
        apps.Verify(a => a.KeepGrants("notes", It.Is<IReadOnlyCollection<string>>(permissions => permissions.Contains("edit")), It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task AQueuedVersionThatDoesNotStartIsTakenBack()
    {
        Installed(Make.App() with { PendingVersion = "2.0.0" });
        Directory.CreateDirectory(folders.Release("notes", "2.0.0"));
        host.Setup(h => h.Start(It.Is<AppRecord>(app => app.Version == "2.0.0"), It.IsAny<CancellationToken>())).ThrowsAsync(new PortalException("It broke."));

        await manager.StartAll();

        Assert.Equal(("1.0.0", null), (saved[^1].Version, saved[^1].PendingVersion));
        Assert.Contains("1.0.0 was restored. It broke.", saved[^1].Error);
        Assert.Equal("1.0.0", started[^1].Version);
        Assert.False(Directory.Exists(folders.Release("notes", "2.0.0")));
    }

    [Fact]
    public async Task AQueuedVersionThatNeedsAPortalThatDidNotComeIsDropped()
    {
        Installed(Make.App() with { PendingVersion = "2.0.0" });
        files.Setup(f => f.Read(folders.Module("notes", "2.0.0"))).Returns(Make.Module(library: "1.1.0"));

        await manager.StartAll();

        Assert.Equal(("1.0.0", null), (saved[^1].Version, saved[^1].PendingVersion));
        Assert.Contains("needs portal 1.1.0", saved[^1].Error);
        Assert.Equal("1.0.0", Assert.Single(started).Version);
    }

    [Fact]
    public async Task VerifyingLoadsWhatARestartWouldLoad()
    {
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([Make.App() with { PendingVersion = "2.0.0" }, Make.App("other"), Make.App("off") with { IsEnabled = false }]);
        List<IReadOnlyList<ModuleToCheck>> checks = [];
        check.Setup(c => c.Run(It.IsAny<IReadOnlyList<ModuleToCheck>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<ModuleToCheck>, string?, CancellationToken>((modules, _, _) => checks.Add(modules))
            .ReturnsAsync([new ModuleProblem { Id = "notes", Error = "Broken." }]);

        Assert.Equal(["notes 2.0.0: Broken."], await manager.Verify());
        Assert.Equal(folders.Module("notes", "2.0.0"), Assert.Single(checks[^1]).File);

        // A new portal is a change for every running app.
        updater.Setup(u => u.Queued).Returns("1.5.0");
        updater.Setup(u => u.QueuedExecutable).Returns("/portal.new");
        await manager.Verify();
        Assert.Equal(["notes", "other"], checks[^1].Select(module => module.Id));
        check.Verify(c => c.Run(It.IsAny<IReadOnlyList<ModuleToCheck>>(), "/portal.new", It.IsAny<CancellationToken>()));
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
        host.Verify(h => h.Forget("notes", It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task OnlyDeclaredSettingsAreSaved()
    {
        Installed(Make.App() with { Manifest = Make.Manifest() with { Settings = [new ManifestSetting { Id = "greeting", Name = "Greeting" }] } });

        await manager.SaveSettings("notes", new Dictionary<string, string?> { ["greeting"] = "Hi", ["other"] = "x" });

        apps.Verify(a => a.SetSetting("notes", "greeting", "Hi", It.IsAny<CancellationToken>()));
        apps.Verify(a => a.SetSetting("notes", "other", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Single(started);
    }

    [Fact]
    public async Task AStoppedAppStaysStopped()
    {
        Installed();

        await manager.Stop("notes");

        Assert.False(saved[^1].IsEnabled);
        host.Verify(h => h.Stop("notes", It.IsAny<CancellationToken>()));
        await manager.Start("notes");
        Assert.True(saved[^1].IsEnabled);
    }

    [Fact]
    public async Task StartingLeavesStoppedAppsAlone()
    {
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([Make.App() with { IsEnabled = false }]);
        Installed(Make.App() with { IsEnabled = false });

        await manager.StartAll();

        Assert.Empty(started);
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
    public async Task TheEndOfALogIsRead()
    {
        Assert.Empty(await manager.Log("notes"));
        Directory.CreateDirectory(folders.Root("notes"));
        await File.WriteAllTextAsync(folders.Log("notes"), new string('x', 100 * 1024));

        Assert.Equal(64 * 1024, (await manager.Log("notes")).Length);
    }

    [Fact]
    public async Task WhatComesWithThePortalAndIsNotInstalledIsAvailable()
    {
        Comes("1.0.0", "notes", "tasks");
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([Make.App()]);

        Assert.Equal("tasks", Assert.Single(await manager.Available()).Id);
    }

    [Fact]
    public async Task AModuleOfThePortalIsInstalledFromTheReleaseOfTheRunningVersion()
    {
        Comes("1.0.0", "notes");

        await manager.Install("notes", "notes");

        Assert.Equal(("1.0.0", true, "cjmarkwardt/Portal"), (saved[^1].Version, saved[^1].IsBundled, saved[^1].Repository));
        package.Verify(p => p.Fetch(It.IsAny<ReleaseInfo>(), "notes.dll", It.IsAny<string>(), It.IsAny<CancellationToken>()));
        Assert.Equal("notes", Assert.Single(started).Id);
    }

    [Theory]
    [InlineData("tasks")]
    [InlineData("other")]
    public async Task OnlyAModuleThePortalComesWithCanBeInstalledByName(string id)
    {
        // The file of "tasks" says it is another module.
        Comes("1.0.0", "notes", "tasks");

        await Assert.ThrowsAsync<PortalException>(() => manager.Install(id, "tasks"));
        Assert.Empty(saved);
    }

    [Fact]
    public async Task UpdatingThePortalQueuesItsModulesWithIt()
    {
        AppRecord bundled = Make.App() with { IsBundled = true };
        AppRecord gone = Make.App("gone") with { IsBundled = true };
        apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([bundled, gone, Make.App("other")]);
        apps.Setup(a => a.Find("notes", It.IsAny<CancellationToken>())).ReturnsAsync(bundled);
        apps.Setup(a => a.Find("gone", It.IsAny<CancellationToken>())).ReturnsAsync(gone);
        updater.Setup(u => u.Stage(It.IsAny<CancellationToken>())).Callback(() => updater.Setup(u => u.Queued).Returns("1.1.0"));
        Comes("1.1.0", "notes");

        string problem = Assert.Single(await manager.UpdatePortal());

        Assert.Equal("gone: Portal 1.1.0 does not come with it, so it stays at 1.0.0.", problem);
        Assert.Contains(saved, app => app.Id == "notes" && app.PendingVersion == "1.1.0");
        Assert.True(File.Exists(folders.Module("notes", "1.1.0")));
        releases.Verify(r => r.Latest(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CancellingThePortalDropsTheModulesThatCameWithIt()
    {
        AppRecord bundled = Make.App() with { IsBundled = true, PendingVersion = "1.1.0", LatestVersion = "1.1.0" };
        Installed(bundled);
        Directory.CreateDirectory(folders.Release("notes", "1.1.0"));
        updater.Setup(u => u.Queued).Returns("1.1.0");

        await manager.CancelPortal();

        updater.Verify(u => u.Cancel(It.IsAny<CancellationToken>()));
        Assert.Equal((null, "1.0.0"), (saved[^1].PendingVersion, saved[^1].LatestVersion));
        Assert.False(Directory.Exists(folders.Release("notes", "1.1.0")));
    }

    [Theory]
    [InlineData(null, "1.0.0")]
    [InlineData("1.1.0", "1.1.0")]
    public async Task AModuleOfThePortalFollowsItsVersion(string? queued, string latest)
    {
        Installed(Make.App(version: "0.9.0") with { IsBundled = true });
        updater.Setup(u => u.Queued).Returns(queued);
        Comes(latest, "notes");

        await manager.CheckForUpdate("notes");

        Assert.Equal(latest, saved[^1].LatestVersion);
    }

    private void Comes(string version, params string[] ids)
    {
        bundle.Setup(b => b.Modules(version, It.IsAny<CancellationToken>())).ReturnsAsync([.. ids.Select(id => new BundledModule { Id = id, Name = id })]);
        bundle.Setup(b => b.Release(version, It.IsAny<CancellationToken>())).ReturnsAsync(new ReleaseInfo { Version = version });
    }

    private void Installed(AppRecord? app = null)
    {
        AppRecord record = app ?? Make.App();
        apps.Setup(a => a.Find("notes", It.IsAny<CancellationToken>())).ReturnsAsync(record);
        if (record.PendingVersion is not null)
        {
            apps.Setup(a => a.List(It.IsAny<CancellationToken>())).ReturnsAsync([record]);
        }
    }

    private void Release(string version, string source = "owner/name", string? token = null)
        => releases.Setup(r => r.Latest(source, token, It.IsAny<CancellationToken>())).ReturnsAsync(new ReleaseInfo { Version = version });
}
