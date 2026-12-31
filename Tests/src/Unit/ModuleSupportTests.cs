namespace Markwardt.Portal.Tests.Unit;

public sealed class ModuleSupportTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task CrashesCountWhileTheyAreRecent()
    {
        FakeTime time = new();
        CrashLog crashes = new(Make.Config(folder.Path), time);
        await crashes.Starting("notes", "1.0.0");
        Assert.Equal("1.0.0", await crashes.Interrupted("notes"));
        crashes.Started("notes");
        Assert.Null(await crashes.Interrupted("notes"));

        crashes.Crashed("notes");
        crashes.Crashed("notes");
        Assert.False(await crashes.Repeated("notes"));
        crashes.Crashed("notes");
        Assert.True(await crashes.Repeated("notes"));
        time.Advance(TimeSpan.FromHours(2));
        Assert.False(await crashes.Repeated("notes"));

        crashes.Clear("notes");
        Assert.False(await crashes.Repeated("other"));
    }

    [Fact]
    public async Task ALogIsMovedAsideWhenItGrowsLarge()
    {
        string file = folder.File("app.log");
        using ModuleLog log = new(file, new FakeTime());
        log.CreateLogger("Notes").LogError(new InvalidOperationException("broke"), "Something {Kind}", "failed");
        Assert.Contains("error: Notes: Something failed", await File.ReadAllTextAsync(file));
        await File.WriteAllTextAsync(file, new string('x', 6 * 1024 * 1024));

        log.Write("information", "Portal", "Started.");

        Assert.True(File.Exists($"{file}.1"));
        Assert.DoesNotContain("x", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task ACheckThatDoesNotRunIsReported()
    {
        Mock<ICommandRunner> commands = new();
        PortalConfig config = Make.Config(folder.Path);
        ModuleCheck check = new(commands.Object, new AppFolders(config), new PortalInstallation { Executable = "/portal", Version = "1.0.0" }, config);
        ModuleToCheck module = new() { Id = "notes", File = "app.dll", Settings = new Dictionary<string, string>() };
        commands.Setup(c => c.Run("/portal", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync((1, "no such command"));
        commands.Setup(c => c.Run("/portal.new", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((0, $"noise of a module\n{ModuleCheck.Marker}[{{\"id\":\"notes\",\"error\":\"Broken.\"}}]\n"));

        await Assert.ThrowsAsync<PortalException>(() => check.Run([module], null));
        Assert.Equal("Broken.", Assert.Single(await check.Run([module], "/portal.new")).Error);
        Assert.Empty(await check.Run([], null));
        Assert.Empty(Directory.GetFiles(folder.File("staging")));
    }

    [Fact]
    public async Task AModulesFilesAreWrittenOncePerBuild()
    {
        ModuleFiles files = new(new PortalInstallation { Executable = null, Version = "1.0.0" });

        LoadedModule first = await files.Extract(Published.Open(), folder.File("built"));
        File.WriteAllText(Path.Combine(first.Files, "kept"), string.Empty);
        LoadedModule again = await files.Extract(Published.Open(), folder.File("built"));

        Assert.Equal(first.Folder, again.Folder);
        Assert.StartsWith("1.0.0-", Path.GetFileName(first.Folder));
        Assert.True(File.Exists(Path.Combine(first.Files, "kept")));
        Assert.True(File.Exists(Path.Combine(first.Files, PortalProtocol.ManifestFile)));
        Assert.True(File.Exists(Path.Combine(first.Worker, "OpenFixture.Worker.dll")));
        Assert.Single(Directory.GetDirectories(folder.File("built")));
        Assert.Throws<PortalException>(() => BuiltInModule.Read(typeof(PortalServer).Assembly));
    }

    [Fact]
    public async Task ANewModuleGetsASubdomainNothingElseUses()
    {
        Database database = new(folder.File("portal.db"));
        await database.Initialize();
        AppStore apps = new(database, Published.Fixtures());

        Assert.Equal(["fixture", "open"], await apps.Register("1.0.0", "fixture"));
        Assert.Empty(await apps.Register("2.0.0", "fixture"));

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
