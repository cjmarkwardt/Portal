namespace Markwardt.Portal.Dev.Tests;

/// <summary>The real runner against the server, both with real workers, without isolation and with the stand-in engine.</summary>
public sealed class RunnerFlowTests
{
    [Fact]
    public async Task ARunnerRunsALocalActionAndALocalEnginesWork()
    {
        string root = Directory.CreateTempSubdirectory("devr-").FullName;
        await using WebApplication worker = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = Path.Combine(root, "s.sock"), Data = Path.Combine(root, "server"), IsDirect = true, IsStandIn = true });
        await using WebApplication local = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = Path.Combine(root, "l.sock"), Data = Path.Combine(root, "local"), IsDirect = true, IsStandIn = true });
        await worker.StartAsync();
        await local.StartAsync();
        try
        {
            await using Rig rig = await Rig.Create(listen: true, socket: Path.Combine(root, "s.sock"));
            using CancellationTokenSource stop = new(TimeSpan.FromSeconds(100));
            Task events = Follow(rig, stop.Token);

            PairingCode code = await rig.Send("developer", new CreatePairing());
            using HttpClient http = new();
            string url = rig.App.Urls.First();
            DevClient pairing = new(http, new() { Url = url, Token = "", ComputerId = "" });
            PairResult paired = await pairing.Send(new PairRunner { Code = code.Code, ComputerName = "laptop", Platform = "linux" });

            Mock<IPortal> localPortal = new();
            localPortal.Setup(item => item.WorkerSocket).Returns(Path.Combine(root, "l.sock"));
            await using LocalWorkerStand localWorker = new(new WorkerClient(localPortal.Object));
            RunnerPaths paths = new(Path.Combine(root, "runner")) { Downloads = Path.Combine(root, "downloads") };
            paths.Create();
            Directory.CreateDirectory(paths.Temporary);
            Directory.CreateDirectory(paths.Blobs);
            DevClient client = new(http, new() { Url = url, Token = paired.Token, ComputerId = paired.ComputerId });
            Mock<IDotnet> dotnet = new();
            dotnet.Setup(item => item.Sdk(It.IsAny<CancellationToken>())).ReturnsAsync("dotnet");
            Mock<IUpdater> updater = new();
            updater.Setup(item => item.Version).Returns("1.0.0");
            Agent agent = new(client, new CopyStore(paths, client), new ActionRunner(paths, client, dotnet.Object), new WorkRunner(paths, client, localWorker), localWorker, updater.Object, TextWriter.Null);
            Task running = agent.Run(stop.Token);

            await Until(async () => (await rig.Send("developer", new GetComputers())).Computers is [{ IsOnline: true }], stop.Token);
            await rig.Store.Run(() => rig.Store.Global.Computers.Find(paired.ComputerId)!.IsIsolationReady = true);
            string engine = (await rig.Send("developer", new SaveEngine
            {
                SuiteId = rig.SuiteId,
                Engine = new() { Id = "", Name = "Mine", Provider = ProviderKind.Claude, IsLocal = true, ComputerId = paired.ComputerId },
            })).Id;

            string change = await rig.Report(text: "Add a script");
            await rig.Send("developer", new SendPrompt
            {
                ChangeId = change,
                EngineId = engine,
                Text = "write Play.cs File.WriteAllText(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable(\"DEV_OUTPUT\")!, \"made.txt\"), \"made\");",
            });
            await Until(async () => (await rig.Change(change)).Summary.State is ChangeState.Ready or ChangeState.Paused, stop.Token);
            ChangeView view = await rig.Change(change);
            Assert.True(view.Summary.State == ChangeState.Ready, view.Pause?.Reason);
            Assert.Contains((await rig.Send("developer", new GetChangedFiles { ChangeId = change })).Files, file => file.Path == "Play.cs");

            string action = (await rig.Send("owner", new SaveAction
            {
                Action = new() { Id = "", ProductId = rig.ProductId, Name = "Play", Script = "Play.cs", Kind = ActionKind.Custom, IsRemote = false, RoleIds = [await rig.Role("Developer")] },
            })).Id;
            string run = (await rig.Send("developer", new RunAction { ActionId = action, ChangeId = change, ComputerId = paired.ComputerId })).Id;
            await Until(async () => (await rig.Send("developer", new GetRun { RunId = run })).State is RunState.Succeeded or RunState.Failed, stop.Token);
            RunInfo info = await rig.Send("developer", new GetRun { RunId = run });
            Assert.True(info.State == RunState.Succeeded, info.Output);
            Assert.Equal("made", await File.ReadAllTextAsync(Path.Combine(paths.Downloads, "made.txt")));

            await stop.CancelAsync();
            await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            await events.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }
        finally
        {
            await worker.StopAsync();
            await local.StopAsync();
            using System.Diagnostics.Process remove = System.Diagnostics.Process.Start("sh", ["-c", "chmod -R u+w \"$1\"; rm -rf \"$1\"", "sh", root]);
            await remove.WaitForExitAsync();
        }
    }

    private static async Task Follow(Rig rig, CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            await rig.Get<IEventProcessor>().Pump(cancellation);
            await Task.Delay(100, cancellation);
        }
    }

    private static async Task Until(Func<Task<bool>> done, CancellationToken cancellation)
    {
        while (!await done())
        {
            await Task.Delay(200, cancellation);
        }
    }

    /// <summary>The runner's local worker, reached over its socket.</summary>
    private sealed class LocalWorkerStand(WorkerClient client) : ILocalWorker
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
            => client.Send(request, cancellation);

        public ValueTask DisposeAsync()
        {
            client.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
