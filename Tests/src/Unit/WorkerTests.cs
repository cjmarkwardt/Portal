namespace Markwardt.Portal.Tests.Unit;

public sealed class WorkerTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<ICommandRunner> commands = new();
    private readonly List<string> ran = [];

    public WorkerTests()
        => commands.Setup(c => c.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Returns<string, IReadOnlyList<string>, CancellationToken>((_, arguments, _) =>
            {
                ran.Add(string.Join(' ', arguments.Skip(1)));
                return Task.FromResult((0, string.Empty));
            });

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task UnderSystemdAWorkerIsAUnitThatIsOnlyRestartedWhenItChanged()
    {
        PortalConfig config = Make.Config(folder.Path);
        SystemdWorkerHost host = new(commands.Object, config);
        WorkerSpec worker = new() { Id = "dev", Program = "/apps/1.0.0/worker/My $Worker.dll", Data = "/data/100%", Socket = "/run/worker.sock" };
        string unit = Path.Combine(config.UnitFolder, "portal-worker-dev.service");

        await host.Start(worker);

        string text = await File.ReadAllTextAsync(unit);
        Assert.Contains("Environment=\"PORTAL_WORKER_SOCKET=/run/worker.sock\"", text);
        Assert.Contains("Environment=\"PORTAL_WORKER_DATA=/data/100%%\"", text);
        Assert.Contains("\"/apps/1.0.0/worker/My $$Worker.dll\"", text);
        Assert.Contains("Restart=always", text);
        Assert.Equal(["daemon-reload", "enable portal-worker-dev.service", "restart portal-worker-dev.service"], ran);

        // The portal restarting with the same module leaves it running, and stopping the portal does not stop it.
        ran.Clear();
        await host.Start(worker);
        await host.Shutdown();
        Assert.Equal(["is-active portal-worker-dev.service"], ran);

        ran.Clear();
        await host.Start(worker with { Program = "/apps/1.1.0/worker/Worker.dll" });
        Assert.Contains("restart portal-worker-dev.service", ran);

        ran.Clear();
        await host.Stop("dev");
        Assert.Equal(["disable --now portal-worker-dev.service"], ran);
        await host.Remove("dev");
        Assert.False(File.Exists(unit));
        ran.Clear();
        await host.Remove("dev");
        Assert.Empty(ran);
    }

    [Fact]
    public async Task AUnitThatDoesNotStartIsSaid()
    {
        commands.Setup(c => c.Run("systemctl", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync((1, "no such bus"));
        SystemdWorkerHost host = new(commands.Object, Make.Config(folder.Path));

        PortalException refused = await Assert.ThrowsAsync<PortalException>(() => host.Start(new WorkerSpec { Id = "dev", Program = "/w.dll", Data = "/d", Socket = "/s" }));

        Assert.Contains("no such bus", refused.Message);
    }

    [Fact]
    public void ASocketPathStaysShortEnoughForLinux()
    {
        Assert.Equal(Path.Combine("/srv/portal", "apps", "dev", "data", "worker", "worker.sock"), new AppFolders(Make.Config("/srv/portal")).Socket("dev"));

        string deep = new AppFolders(Make.Config($"/srv/{new string('x', 120)}")).Socket("dev");
        Assert.True(Encoding.UTF8.GetByteCount(deep) < 108, deep);
        Assert.NotEqual(deep, new AppFolders(Make.Config($"/srv/{new string('y', 120)}")).Socket("dev"));
    }
}
