namespace Markwardt.Portal.Dev.Tests;

/// <summary>The real runner of a rig's user, with a worker of its own, without isolation and with the stand-in engine.</summary>
internal sealed class LiveRunner : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly WebApplication worker;
    private readonly WorkerClient client;
    private readonly HttpClient http = new();
    private Task running = Task.CompletedTask;

    private LiveRunner(WebApplication worker, WorkerClient client)
    {
        this.worker = worker;
        this.client = client;
    }

    /// <summary>The registration.</summary>
    public string Id { get; private set; } = "";

    /// <summary>Starts a runner below a folder and registers it to a user of a listening rig.</summary>
    /// <param name="rig">The module.</param>
    /// <param name="root">A short folder, since a socket's path may not be long.</param>
    /// <param name="user">Whose it is.</param>
    /// <returns>The runner, connected.</returns>
    public static async Task<LiveRunner> Start(Rig rig, string root, string user)
    {
        string socket = Path.Combine(root, "l.sock");
        WebApplication worker = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = socket, Data = Path.Combine(root, "local"), IsDirect = true, IsRunner = true, IsStandIn = true });
        await worker.StartAsync();
        Mock<IPortal> portal = new();
        portal.Setup(item => item.WorkerSocket).Returns(socket);
        LiveRunner runner = new(worker, new(portal.Object));
        await runner.Begin(rig, root, user);
        return runner;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        client.Dispose();
        await worker.StopAsync();
        await worker.DisposeAsync();
        http.Dispose();
        stop.Dispose();
    }

    private async Task Begin(Rig rig, string root, string user)
    {
        string url = rig.App.Urls.First();
        RunnerPaths paths = new(Path.Combine(root, "runner")) { Downloads = Path.Combine(root, "downloads") };
        paths.Create();
        Directory.CreateDirectory(paths.Temporary);
        Directory.CreateDirectory(paths.Blobs);
        ConfigStore configs = new(paths);
        await configs.Change(_ => new() { Url = url, MachineId = "live" }, stop.Token);
        Mock<IDotnet> dotnet = new();
        dotnet.Setup(item => item.Sdk(It.IsAny<CancellationToken>())).ReturnsAsync("dotnet");
        Mock<IUpdater> updater = new();
        updater.Setup(item => item.Version).Returns("1.0.0");
        AccountStore accounts = new(paths);
        CopyStore copies = new(paths);
        LocalWorkerStand stand = new(client);
        WorkerFeed feed = new(stand);
        DevAddress address = new(url, at => new DevClient(http, at, string.Empty), configs, TimeProvider.System, TextWriter.Null);
        Agent agent = new(
            paths,
            configs,
            token => new DevClient(http, url, token),
            copies,
            new ActionRunner(paths, dotnet.Object, copies, Mock.Of<IDesktop>(item => item.Variables(It.IsAny<CancellationToken>()) == Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>())), Mock.Of<INetwork>()),
            new WorkRunner(paths, stand, accounts, feed),
            new ScriptRunner(paths, stand, copies, feed),
            new AskRunner(stand, accounts),
            new EngineDesk(stand, accounts, TextWriter.Null),
            new IsolationState(stand),
            stand,
            updater.Object,
            Mock.Of<IAutostart>(),
            Mock.Of<ILocalServer>(),
            address,
            TextWriter.Null);
        running = agent.Run(stop.Token);
        Id = (await agent.Register(new() { Code = (await rig.Send(user, new CreatePairing())).Code }, stop.Token)).Id;

        // Engines can be added once it is connected and has said that they can run.
        Stopwatch waited = Stopwatch.StartNew();
        while (!rig.Get<IRunnerLink>().IsOnline(Id) || !await rig.Store.Run(() => rig.Store.Global.Runners.Find(Id)!.IsIsolationReady))
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), "Waited too long for the runner.");
            await Task.Delay(100, stop.Token);
        }
    }

    /// <summary>The runner's local worker, reached over its socket.</summary>
    private sealed class LocalWorkerStand(WorkerClient client) : ILocalWorker
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
            => client.Send(request, cancellation);

        public ValueTask DisposeAsync()
            => ValueTask.CompletedTask;
    }
}
