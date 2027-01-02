namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// The real runner against the server, both with real workers, without isolation and with the stand-in engine: what a
/// developer does from registering it to removing the engine, running an action while a queued prompt waits its turn,
/// asking the runner the way Dev's pages do.
/// </summary>
public sealed class RunnerFlowTests
{
    [Fact]
    public async Task ARunnerIsRegisteredGivenAnEngineThatWorksOnAChangeRunsAnActionBetweenPromptsAndLosesTheEngine()
    {
        string root = Directory.CreateTempSubdirectory("devr-").FullName;
        await using WebApplication worker = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = Path.Combine(root, "s.sock"), Data = Path.Combine(root, "server"), IsDirect = true });
        await using WebApplication local = Markwardt.Portal.Dev.Worker.WorkerHost.Build(new() { Socket = Path.Combine(root, "l.sock"), Data = Path.Combine(root, "local"), IsDirect = true, IsRunner = true, Prompter = new StandInScript().Open });
        await worker.StartAsync();
        await local.StartAsync();
        try
        {
            await using Rig rig = await Rig.Create(listen: true, socket: Path.Combine(root, "s.sock"));
            using CancellationTokenSource stop = new(TimeSpan.FromSeconds(150));
            Task events = Follow(rig, stop.Token);
            string url = rig.App.Urls.First();

            Asked asked = new();
            using HttpClient http = new(asked);
            await using LocalWorkerStand localWorker = new(Path.Combine(root, "l.sock"));
            RunnerPaths paths = new(Path.Combine(root, "runner")) { Downloads = Path.Combine(root, "downloads") };
            paths.Create();
            Directory.CreateDirectory(paths.Temporary);
            ConfigStore configs = new(paths);
            await configs.Change(_ => new() { Url = url, MachineId = "machine" }, stop.Token);
            Mock<IDotnet> dotnet = new();
            dotnet.Setup(item => item.Sdk(It.IsAny<CancellationToken>())).ReturnsAsync("dotnet");
            Mock<IUpdater> updater = new();
            updater.Setup(item => item.Version).Returns(rig.RunnerVersion);
            AccountStore accounts = new(paths);
            GitTool git = new(paths, new Commands(), http);
            Repositories repositories = new(paths, git);
            StateFetcher fetcher = new(new PackProtocol());
            CopyStore copies = new(paths, repositories, fetcher);
            ContentStore contents = new(paths);
            WorkerFeed feed = new(localWorker);
            int port = FreePort();
            DevAddress address = new(url, at => new DevClient(http, at, string.Empty), configs, TimeProvider.System, TextWriter.Null);
            Agent agent = new(
                paths,
                configs,
                token => new DevClient(http, url, token),
                copies,
                new CopyBrowser(paths, copies, repositories),
                repositories,
                contents,
                git,
                new ActionRunner(paths, dotnet.Object, copies, Mock.Of<IDesktop>(item => item.Variables(It.IsAny<CancellationToken>()) == Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>())), Mock.Of<INetwork>()),
                new WorkRunner(paths, localWorker, accounts, new ModelServers(paths), feed, fetcher, new WorkPusher(localWorker), new JournalRelay(localWorker), new ImageRelay(paths, localWorker), TimeProvider.System),
                new ScriptRunner(paths, localWorker, fetcher, contents, feed),
                new AskRunner(paths, localWorker, accounts, new ModelServers(paths), fetcher, feed, new JournalRelay(localWorker)),
                new EngineDesk(localWorker, accounts, new ModelServers(paths), feed, new ImageRelay(paths, localWorker), TextWriter.Null),
                new IsolationState(localWorker),
                Mock.Of<IIsolationKeeper>(),
                new LayoutUpgrade(paths, configs),
                localWorker,
                updater.Object,
                Mock.Of<IAutostart>(),
                new LocalServer(address, new LocalCallers(), [port], TextWriter.Null),
                address,
                TextWriter.Null);
            Task running = agent.Run(stop.Token);
            Page page = new(http, $"http://127.0.0.1:{port}/", new Uri(url).GetLeftPart(UriPartial.Authority));

            // Set up but registered nowhere, then registered to the developer's account from their page.
            await Until(async () => await page.Listens(stop.Token), stop.Token);
            LocalStatus before = await page.Ask(new GetLocalStatus(), stop.Token);
            PairingCode code = await rig.Send("developer", new CreatePairing());
            string runner = (await page.Ask(new LocalRegister { Code = code.Code }, stop.Token)).Id;
            Assert.Empty(before.Registrations);
            Assert.Equal([runner], (await page.Ask(new GetLocalStatus(), stop.Token)).Registrations);

            string engine = (await rig.Send("developer", new SaveEngine { RunnerId = runner, Engine = new() { Id = "", Name = "Mine", Provider = ProviderKind.Claude, ApiKey = "key" } })).Id;

            // The developer's agent is made the suite's, so that all its work goes to this runner.
            await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
            string mine = await rig.AddAgent("Mine", "developer", [[engine]]);
            await rig.Send("developer", new SaveAgentDefault { SuiteId = rig.SuiteId, Default = new() { Use = DefaultUse.NewChanges, Groups = [[mine]] } });

            string change = await rig.Report(text: "Add a script");
            await rig.Send("developer", new SendPrompt
            {
                ChangeId = change,
                Text = "write Play.cs System.IO.File.WriteAllText(\"left.txt\", \"left\"); File.WriteAllText(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable(\"DEV_OUTPUT\")!, \"made.txt\"), System.IO.File.Exists(\"second.txt\") ? \"both\" : \"first\");\n"
                    + "write Slow.cs Console.WriteLine(\"started\"); Thread.Sleep(TimeSpan.FromMinutes(5));\n"
                    + "write actions.json {\"actions\":{\"Play\":\"Play.cs\",\"Slow\":\"Slow.cs\"}}\n"
                    + "sleep 3",
            });
            await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "sleep 20\nwrite second.txt 2", Queue = true });
            Assert.Single((await rig.Change(change)).Queued);

            // The action runs from the checkpoint of the first prompt while the second is still to be done.
            await Until(async () => (await rig.Change(change)).CheckpointTime is not null, stop.Token);
            RunStarted run = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", ChangeId = change });
            await page.Ask(new LocalRun { RunId = run.Id, Ticket = run.Ticket! }, stop.Token);
            await Until(async () => (await rig.Send("developer", new GetRun { RunId = run.Id })).State is RunState.Succeeded or RunState.Failed, stop.Token);
            RunInfo info = await rig.Send("developer", new GetRun { RunId = run.Id });
            Assert.True(info.State == RunState.Succeeded, info.Output);
            Assert.Equal("first", await File.ReadAllTextAsync(Path.Combine(paths.Downloads, "made.txt")));

            // What the run left beside the change's files is shown by the runner, to the page on its computer.
            LocalListing left = await page.Ask(new GetLocalFiles { ChangeId = change }, stop.Token);
            Assert.Equal(["left.txt"], left.Files.Select(file => file.Name));
            Assert.NotNull(left.CheckpointTime);
            Assert.Equal("left", (await page.Ask(new GetLocalFile { ChangeId = change, Path = "left.txt" }, stop.Token)).Text);
            Assert.Equal("left.txt", (await page.Ask(new LocalSaveFile { ChangeId = change, Path = "left.txt" }, stop.Token)).Name);
            await Until(async () => (await rig.Change(change)).Summary.State is ChangeState.Ready or ChangeState.Paused, stop.Token);
            ChangeView view = await rig.Change(change);
            Assert.True(view.Summary.State == ChangeState.Ready, view.Pause?.Reason);
            Assert.Empty(view.Queued);
            Assert.Contains((await rig.Send("developer", new GetChangedFiles { ChangeId = change })).Files, file => file.Path == "second.txt");

            // On Dev's own computer the runner is shown the proof, and fetches the files directly.
            Assert.Contains(asked.Answered, request => request.Path.EndsWith(nameof(ProveServer), StringComparison.Ordinal) && request.Status == HttpStatusCode.OK);

            // A run under way is stopped from the page, which tells Dev and the runner.
            RunStarted slow = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Slow", ChangeId = change });
            await page.Ask(new LocalRun { RunId = slow.Id, Ticket = slow.Ticket! }, stop.Token);
            await Until(async () => (await rig.Send("developer", new GetRun { RunId = slow.Id })).Output.Contains("started", StringComparison.Ordinal), stop.Token);
            await rig.Send("developer", new StopRun { RunId = slow.Id });
            await page.Ask(new LocalStop { RunId = slow.Id }, stop.Token);
            await Until(async () => !(await page.Ask(new GetLocalStatus(), stop.Token)).IsBusy, stop.Token);
            Assert.Equal(RunState.Failed, (await rig.Send("developer", new GetRun { RunId = slow.Id })).State);

            // The line gains another change, and the change's own update brings it in.
            await Land(rig, "write other.txt more", stop.Token);
            Assert.Equal(1, (await rig.Change(change)).Summary.Behind);
            await rig.Send("developer", new UpdateChange { ChangeId = change });
            await Until(async () => (await rig.Change(change)).Summary is { IsUpdating: false, State: not ChangeState.Working }, stop.Token);
            ChangeView updated = await rig.Change(change);
            Assert.True(updated.Summary.Behind == 0, string.Join('\n', updated.Thread.Select(entry => entry.Text)));
            Assert.Contains((await rig.Send("developer", new GetChangedFiles { ChangeId = change })).Files, file => file.Path == "Play.cs");

            // The stand-in gives up on a change that was told to be unresolvable, so the update fails and leaves it as it was.
            await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "unresolvable" });
            await Until(async () => (await rig.Change(change)).Summary.State is ChangeState.Ready, stop.Token);
            updated = await rig.Change(change);
            await Land(rig, "write Play.cs // theirs", stop.Token);
            await rig.Send("developer", new UpdateChange { ChangeId = change });
            await Until(async () => (await rig.Change(change)).Summary is { IsUpdating: false, State: not ChangeState.Working }, stop.Token);
            ChangeView conflicted = await rig.Change(change);
            Assert.Equal((updated.Summary.State, 1), (conflicted.Summary.State, conflicted.Summary.Behind));
            Assert.Contains(conflicted.Thread, entry => entry.Text.Contains("cannot be resolved", StringComparison.Ordinal));
            Assert.DoesNotContain("<<<<<<<", (await rig.Send("developer", new ReadFile { Target = new() { ProductId = rig.ProductId, ChangeId = change }, Path = "Play.cs" })).Text ?? "", StringComparison.Ordinal);

            // A cancelled change leaves no copy on the runner.
            string kept = Path.Combine(paths.Suites, runner, rig.SuiteId, "data", "copies", change);
            Assert.True(Directory.Exists(kept), kept);
            await rig.Send("developer", new CancelChange { ChangeId = change });
            await Until(() => Task.FromResult(!Directory.Exists(kept)), stop.Token);

            await rig.Send("developer", new RemoveEngine { EngineId = engine });
            Assert.DoesNotContain((await rig.Send("developer", new GetAgents())).Engines, item => item.Id == engine);
            await rig.Send("developer", new RemoveRunner { RunnerId = runner });
            await Until(async () => (await configs.Read(stop.Token))!.Registrations.Count == 0, stop.Token);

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

    // Takes another change all the way into the line.
    private static async Task Land(Rig rig, string prompt, CancellationToken cancellation)
    {
        string other = await rig.Report(text: prompt);
        await rig.Send("developer", new SendPrompt { ChangeId = other, Text = prompt });
        await Until(async () => (await rig.Change(other)).Summary.State == ChangeState.Ready, cancellation);
        await rig.Send("developer", new SetComplete { ChangeId = other, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = other });
        await Until(async () => (await rig.Change(other)).Summary.State == ChangeState.Merged, cancellation);
    }

    private static int FreePort()
    {
        using System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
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

    /// <summary>What the runner asked of Dev, and what it was answered.</summary>
    private sealed class Asked() : DelegatingHandler(new HttpClientHandler())
    {
        public ConcurrentQueue<(string Path, HttpStatusCode Status)> Answered { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
            Answered.Enqueue((request.RequestUri!.AbsolutePath, response.StatusCode));
            return response;
        }
    }

    /// <summary>What a page of Dev open on the runner's computer sends it.</summary>
    private sealed class Page(HttpClient http, string url, string origin)
    {
        public async Task<bool> Listens(CancellationToken cancellation)
        {
            try
            {
                await Ask(new GetLocalStatus(), cancellation);
                return true;
            }
            catch (HttpRequestException)
            {
                return false;
            }
        }

        public async Task<T> Ask<T>(IRequest<T> request, CancellationToken cancellation)
        {
            using HttpRequestMessage message = new(HttpMethod.Post, url + request.GetType().Name)
            {
                Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), System.Text.Encoding.UTF8, "application/json"),
            };
            message.Headers.Add("Origin", origin);
            using HttpResponseMessage response = await http.SendAsync(message, cancellation);
            string body = await response.Content.ReadAsStringAsync(cancellation);
            Assert.True(response.IsSuccessStatusCode, body);
            return System.Text.Json.JsonSerializer.Deserialize<T>(body, DevJson.Options)!;
        }
    }
}
