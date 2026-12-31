namespace Markwardt.Portal.Tests.Unit;

public sealed class ModuleSupportTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task ALogIsMovedAsideWhenItGrowsLarge()
    {
        string file = folder.File("app.log");
        ModuleLog log = new(file, new FakeTime());
        log.Write("error", "Notes", "Something failed");
        Assert.Contains("error: Notes: Something failed", await File.ReadAllTextAsync(file));
        await File.WriteAllTextAsync(file, new string('x', 6 * 1024 * 1024));

        log.Write("information", "Portal", "Started.");

        Assert.True(File.Exists($"{file}.1"));
        Assert.DoesNotContain("x", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task WhatAModuleLogsGoesIntoItsOwnLog()
    {
        AppFolders folders = new(Make.Config(folder.Path));
        using ModuleLogs logs = new(Published.Fixtures(), folders, new FakeTime());
        ILogger outside = logs.CreateLogger("Markwardt.Portal.PortalSite");
        outside.LogError("Of the portal");
        logs.CreateLogger("Markwardt.Portal.Fixture.Something").LogError("By its name");
        using (logs.Enter("fixture"))
        {
            outside.LogError("While serving it");
        }

        string log = await File.ReadAllTextAsync(folders.Log("fixture"));

        Assert.Contains("By its name", log);
        Assert.Contains("While serving it", log);
        Assert.DoesNotContain("Of the portal", log);
        Assert.False(File.Exists(folders.Log("open")));
    }

    [Fact]
    public async Task AModuleIsClosedOnceWhatIsInsideItHasLeft()
    {
        ModuleState state = new();
        Assert.Null(state.Enter(() => { }));
        state.Open();
        CancellationToken stopping = state.Stopping;
        bool aborted = false;
        IDisposable inside = state.Enter(() => aborted = true)!;

        Task closing = state.Close();

        Assert.True(stopping.IsCancellationRequested);
        Assert.False(state.IsRunning);
        Assert.Null(state.Enter(() => { }));
        inside.Dispose();
        await closing;
        Assert.False(aborted);
    }

    [Fact]
    public async Task AModulesWorkerIsWrittenOncePerBuild()
    {
        ModuleFiles files = new(new PortalInstallation { Executable = null, Version = "1.0.0" });

        string first = await files.Extract(Published.Open(), folder.File("built"));
        File.WriteAllText(Path.Combine(first, "kept"), string.Empty);
        string again = await files.Extract(Published.Open(), folder.File("built"));

        Assert.Equal(first, again);
        Assert.True(File.Exists(Path.Combine(first, "kept")));
        Assert.True(File.Exists(Path.Combine(first, "OpenFixture.Worker.dll")));
        Assert.Single(Directory.GetDirectories(folder.File("built")));
        Assert.Throws<PortalException>(() => BuiltInModule.Read(typeof(PortalServer).Assembly));
    }

    [Fact]
    public async Task ANewModuleGetsASubdomainNothingElseUses()
    {
        Database database = new(folder.File("portal.db"));
        await database.Initialize();
        AppStore apps = new(database, Published.Fixtures());

        await apps.Register("fixture");
        await apps.Register("fixture");

        Assert.Equal("fixture-2", (await apps.Find("fixture"))!.Subdomain);
        await apps.Move("open", "chat");
        Assert.Equal("open", (await apps.FindBySubdomain("open"))!.Id);
        await apps.Move("fixture", "open");
        Assert.Equal("fixture", (await apps.FindBySubdomain("open"))!.Id);
    }

    [Fact]
    public async Task InstallingHandsThePortsToSystemd()
    {
        Mock<ICommandRunner> commands = new();
        List<string> calls = [];
        commands.Setup(c => c.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, CancellationToken>((_, arguments, _) => calls.Add(string.Join(' ', arguments.Skip(1))))
            .ReturnsAsync((0, string.Empty));
        string executable = folder.File("Markwardt.Portal");
        await File.WriteAllTextAsync(executable, "portal");
        PortalConfig config = Make.Config(folder.Path);

        await new Installer(commands.Object, TextWriter.Null).Install(executable, config, folder.File("config.json"), folder.File("installed"), "portal.service");

        string unit = await File.ReadAllTextAsync(folder.File("units/portal.service"));
        Assert.Contains("Requires=portal.socket", unit);
        Assert.Contains($"Environment={Installer.SupervisedVariable}=1", unit);
        string socket = Installer.Socket(config, sixth: true);
        Assert.Contains("ListenStream=127.0.0.1:5080\nListenStream=[::1]:5080", socket);
        Assert.Contains("ListenStream=127.0.0.1:5081", socket);
        Assert.DoesNotContain("[::1]", Installer.Socket(config, sixth: false));
        Assert.Equal(["daemon-reload", "enable portal.socket portal.service", "stop portal.service", "restart portal.socket", "restart portal.service"], calls);

        commands.Setup(c => c.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync((1, "no bus"));
        PortalException failure = await Assert.ThrowsAsync<PortalException>(() => new Installer(commands.Object, TextWriter.Null).Install(executable, config, folder.File("config.json"), folder.File("installed"), "portal.service"));
        Assert.Contains("no bus", failure.Message);
    }
}
