namespace Markwardt.Portal.Dev.Tests;

/// <summary>The real runner of a rig's user, with a worker of its own, without isolation and with a scripted AI.</summary>
internal sealed class LiveRunner : IAsyncDisposable
{
    private readonly string socket;
    private readonly string data;
    private readonly Uri? openAi;
    private readonly HttpClient http = new();

    // Its conversations outlive the worker, as stored ones do.
    private readonly StandInScript standIn = new();
    private CancellationTokenSource stop = new();
    private WebApplication worker = null!;
    private LocalWorkerStand stand;
    private Func<Agent> make = null!;
    private Task running = Task.CompletedTask;

    private LiveRunner(string root, Uri? openAi)
    {
        socket = Path.Combine(root, "l.sock");
        data = Path.Combine(root, "local");
        this.openAi = openAi;
        stand = new(socket);
    }

    /// <summary>The registration.</summary>
    public string Id { get; private set; } = "";

    /// <summary>Starts a runner below a folder and registers it to a user of a listening rig.</summary>
    /// <param name="rig">The module.</param>
    /// <param name="root">A short folder, since a socket's path may not be long.</param>
    /// <param name="user">Whose it is.</param>
    /// <param name="machine">What tells its computer from others.</param>
    /// <param name="openAi">What stands in for OpenAI.</param>
    /// <returns>The runner, connected.</returns>
    public static async Task<LiveRunner> Start(Rig rig, string root, string user, string machine = "live", Uri? openAi = null)
    {
        LiveRunner runner = new(root, openAi);
        await runner.StartWorker(true);
        await runner.Begin(rig, root, user, machine);
        return runner;
    }

    /// <summary>Ends it and its worker at once, as a computer going down does, and starts both again.</summary>
    /// <returns>A task that ends once both run.</returns>
    public async Task Restart()
    {
        Task stopping = StopWorker();
        await stop.CancelAsync();
        await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await stopping;
        stop.Dispose();
        stop = new();
        await StartWorker(true);
        running = make().Run(stop.Token);
    }

    /// <summary>Ends its worker alone and starts it again, as the runner does with one that stopped.</summary>
    /// <returns>A task that ends once it runs.</returns>
    public async Task RestartWorker()
    {
        await StopWorker();
        await StartWorker(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await stand.DisposeAsync();
        await StopWorker();
        http.Dispose();
        stop.Dispose();
    }

    private async Task StartWorker(bool isFresh)
    {
        worker = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = socket, Data = data, IsDirect = true, IsRunner = true, IsFresh = isFresh, Prompter = standIn.Open, OpenAi = openAi });
        await worker.StartAsync();
    }

    private async Task StopWorker()
    {
        await worker.StopAsync();
        await worker.DisposeAsync();
    }

    private async Task Begin(Rig rig, string root, string user, string machine)
    {
        string url = rig.App.Urls.First();
        RunnerPaths paths = new(Path.Combine(root, "runner")) { Downloads = Path.Combine(root, "downloads") };
        paths.Create();
        Directory.CreateDirectory(paths.Temporary);
        ConfigStore configs = new(paths);
        await configs.Change(_ => new() { Url = url, MachineId = machine }, stop.Token);
        Mock<IDotnet> dotnet = new();
        dotnet.Setup(item => item.Sdk(It.IsAny<CancellationToken>())).ReturnsAsync("dotnet");
        Mock<IUpdater> updater = new();
        updater.Setup(item => item.Version).Returns(rig.RunnerVersion);
        make = () => Make(paths, configs, url, dotnet.Object, updater.Object);
        Agent agent = make();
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

    private Agent Make(RunnerPaths paths, ConfigStore configs, string url, IDotnet dotnet, IUpdater updater)
    {
        AccountStore accounts = new(paths);
        GitTool git = new(paths, new Commands(), http);
        Repositories repositories = new(paths, git);
        StateFetcher fetcher = new(new PackProtocol());
        CopyStore copies = new(paths, repositories, fetcher);
        ContentStore contents = new(paths);
        WorkerFeed feed = new(stand);
        DevAddress address = new(url, at => new DevClient(http, at, string.Empty), configs, TimeProvider.System, TextWriter.Null);
        return new(
            paths,
            configs,
            token => new DevClient(http, url, token),
            copies,
            new CopyBrowser(paths, copies, repositories),
            repositories,
            contents,
            git,
            new ActionRunner(paths, dotnet, copies, Mock.Of<IDesktop>(item => item.Variables(It.IsAny<CancellationToken>()) == Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>())), Mock.Of<INetwork>()),
            new WorkRunner(paths, stand, accounts, new ModelServers(paths), feed, fetcher, new WorkPusher(stand), new JournalRelay(stand), new ImageRelay(paths, stand), new QuickTime(100)),
            new ScriptRunner(paths, stand, fetcher, contents, feed),
            new AskRunner(paths, stand, accounts, new ModelServers(paths), fetcher, feed, new JournalRelay(stand)),
            new EngineDesk(stand, accounts, new ModelServers(paths), feed, new ImageRelay(paths, stand), TextWriter.Null),
            new IsolationState(stand),
            Mock.Of<IIsolationKeeper>(),
            new LayoutUpgrade(paths, configs),
            stand,
            updater,
            Mock.Of<IAutostart>(),
            Mock.Of<ILocalServer>(),
            address,
            TextWriter.Null);
    }
}
