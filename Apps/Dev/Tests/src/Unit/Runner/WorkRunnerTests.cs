namespace Markwardt.Portal.Dev.Tests;

/// <summary>What a runner sends Dev while work goes on.</summary>
public sealed class WorkRunnerTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("devr-").FullName;

    private readonly Mock<ILocalWorker> worker = new();

    private readonly Mock<IDevClient> client = new();

    private readonly Mock<IWorkPusher> pusher = new();

    private readonly Mock<IAccountStore> accounts = new();

    private readonly Mock<IModelServers> servers = new();

    private readonly Mock<IWorkerFeed> feed = new();

    private readonly ConcurrentQueue<MakePush> pushes = new();

    private readonly ConcurrentQueue<ReportJob> reports = new();

    private readonly TaskCompletionSource ending = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public WorkRunnerTests()
    {
        accounts.Setup(item => item.Find(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret());
        client.Setup(item => item.Send(It.IsAny<IRequest<SourceManifest>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SourceManifest { Sources = [new() { ProductId = "product", Name = "App", LineId = "line", Commit = "start" }] });
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Done>, CancellationToken>((request, _) =>
            {
                if (request is ReportJob report)
                {
                    reports.Enqueue(report);
                }
            })
            .ReturnsAsync(new Done());
    }

    public void Dispose()
        => Directory.Delete(folder, true);

    [Fact]
    public async Task WhatChangedIsSentOnItsOwnAndOnlyWhenSomethingDid()
    {
        // Nothing yet, then two states, the first of which is found twice.
        Pushes(6, null, "one", "one", "two", "two");
        Events(Event(WorkerEventKind.Started));

        await Run(300 * 50);

        Assert.Equal(["one", "two"], reports.Select(report => report.Pushed).OfType<string>());
        Assert.All(pushes.SkipLast(1), push => Assert.True(push.IsUnderWay));
        Assert.Equal([true, true, false, false, false, false], pushes.Take(6).Select(push => push.IsFromStart));
        Assert.Equal((false, true), (pushes.Last().IsUnderWay, pushes.Last().IsFromStart));
    }

    [Fact]
    public async Task AStatusSendsNoFiles()
    {
        Pushes(1, "one");
        Events(Event(WorkerEventKind.Started), Event(WorkerEventKind.Status, "Still at it."), Event(WorkerEventKind.Status, "Nearly done."));
        ending.SetResult();

        await Run(1);

        Assert.Equal(["Still at it.", "Nearly done."], reports.Select(report => report.Status).OfType<string>());
        Assert.False(Assert.Single(pushes).IsUnderWay);
        Assert.DoesNotContain(reports, report => report.Pushed is not null);
    }

    [Fact]
    public async Task WhatCouldNotBeSentIsSentTheNextTime()
    {
        int tries = 0;
        pusher.Setup(item => item.Push(client.Object, "job", It.IsAny<MakePush>(), It.IsAny<CancellationToken>())).Returns<IDevClient, string, MakePush, CancellationToken>((_, _, push, _) =>
        {
            pushes.Enqueue(push);
            tries++;
            if (tries == 2)
            {
                ending.TrySetResult();
            }

            return tries == 1 ? throw new HttpRequestException("Dev is not there.") : Task.FromResult<string?>("one");
        });
        Events(Event(WorkerEventKind.Started));

        await Run(300 * 50);

        Assert.Equal(["one"], reports.Select(report => report.Pushed).OfType<string>());
        Assert.Equal([true, true], pushes.Take(2).Select(push => push.IsFromStart));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(25, 25)]
    public async Task TheWorkerIsToldTheIntervalAndWhetherToConfirm(int minutes, int? expected)
    {
        Pushes(1, "one");
        Events();
        ending.SetResult();

        await Run(1, minutes);

        StartJob start = worker.Invocations.SelectMany(call => call.Arguments).OfType<StartJob>().Single();
        Assert.Equal((expected is { } given ? TimeSpan.FromMinutes(given) : (TimeSpan?)null, true), (start.StatusInterval, start.ConfirmsPrompts));
    }

    [Fact]
    public async Task DevIsToldTheModelAGeneralChoiceCameTo()
    {
        Pushes(1, "one");
        Events(Event(WorkerEventKind.Started) with { Model = "opus 5.6" }, Event(WorkerEventKind.Status, "Still at it."));
        ending.SetResult();

        await Run(1);

        Assert.Equal("opus 5.6", Assert.Single(reports, report => report.Status is not null).Model);
        FinishJob finished = client.Invocations.SelectMany(call => call.Arguments).OfType<FinishJob>().Single();
        Assert.Equal("opus 5.6", finished.Model);
    }

    [Theory]
    [InlineData("Claude", false)]
    [InlineData("Local", true)]
    public async Task TheEngineIsSetAsDevSaysAndItsServerStartedAsThisComputerSays(string provider, bool isStarted)
    {
        servers.Setup(item => item.Find("http://localhost:11434", It.IsAny<CancellationToken>())).ReturnsAsync("ollama serve");
        Pushes(1, "one");
        Events();
        ending.SetResult();

        await Run(1, set: job => job with { Provider = provider, Server = "http://localhost:11434", Address = "https://router.example", Connectors = ["mail"], ContextTokens = 4096, Model = "@strong" });

        EngineSpec engine = worker.Invocations.SelectMany(call => call.Arguments).OfType<StartJob>().Single().Engine;
        Assert.Equal(("https://router.example", 4096, "@strong"), (engine.Address, engine.ContextTokens, engine.Model));
        Assert.Equal(["mail"], engine.Connectors);
        Assert.Equal(isStarted ? "ollama serve" : null, engine.ServerCommand);
    }

    [Fact]
    public async Task HelpersAreGivenTheKeysOfTheirEnginesAndWhatTheyUseIsToldApart()
    {
        accounts.Setup(item => item.Find("registration", "second", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret { ApiKey = "key" });
        Pushes(1, "one");
        WorkerEvent Used(long tokens, bool isLimit = false)
            => Event(WorkerEventKind.Usage) with { HelperUse = new() { Name = "Reviewer", Tokens = tokens, IsLimit = isLimit, IsUnavailable = isLimit, Windows = [new() { Name = $"{tokens}", Percent = 1 }] } };
        HelperTask task = new() { Id = "1", Name = "Reviewer", Text = "Review it", State = HelperState.Working };
        Events(Event(WorkerEventKind.Started), Event(WorkerEventKind.Helper) with { HelperTask = task }, Used(5), Used(6), Event(WorkerEventKind.Status, "Still at it."), Used(7, true), Used(8));
        ending.SetResult();

        bool isUsable = await Run(1);

        StartJob start = worker.Invocations.SelectMany(call => call.Arguments).OfType<StartJob>().Single();
        Assert.Equal(("Reviewer", "Reviews", "second", "key", ProviderKind.Codex), (start.Helpers[0].Name, start.Helpers[0].Purpose, start.Helpers[0].Engine.EngineId, start.Helpers[0].Engine.ApiKey, start.Helpers[0].Engine.Provider));
        Assert.True(start.HelpsItself);
        Assert.Equal(task, reports.Select(report => report.HelperTask).OfType<HelperTask>().Single());

        // With a status, at once at a limit, and the rest at the end.
        FinishJob finished = client.Invocations.SelectMany(call => call.Arguments).OfType<FinishJob>().Single();
        Assert.Equal([(11, false, 2), (7, true, 1)], reports.SelectMany(report => report.HelperUses).Select(use => (use.Tokens, use.IsLimit, use.Windows.Count)));
        Assert.Equal((8, 0), (Assert.Single(finished.HelperUses).Tokens, finished.Tokens));
        Assert.False(isUsable);
    }

    // The copy as it is found each time, the last state staying. The work ends once it was looked at that often.
    private void Pushes(int count, params string?[] states)
    {
        int looked = 0;
        pusher.Setup(item => item.Push(client.Object, "job", It.IsAny<MakePush>(), It.IsAny<CancellationToken>())).ReturnsAsync((IDevClient _, string _, MakePush push, CancellationToken _) =>
        {
            pushes.Enqueue(push);
            string? state = states[Math.Min(looked, states.Length - 1)];
            looked++;
            if (looked == count)
            {
                ending.TrySetResult();
            }

            return state;
        });
    }

    // What the worker tells at once; it completes when the test says so.
    private void Events(params WorkerEvent[] events)
    {
        Queue<WorkerEvent> waiting = new(events);
        feed.Setup(item => item.Next("job", It.IsAny<CancellationToken>())).Returns(async () =>
        {
            if (waiting.TryDequeue(out WorkerEvent? next))
            {
                return [next];
            }

            await ending.Task;
            return [Event(WorkerEventKind.Completed, "Done.")];
        });
    }

    private WorkerEvent Event(WorkerEventKind kind, string text = "")
        => new() { Number = 1, JobId = "job", Kind = kind, Text = text };

    private Task<bool> Run(int speed, int minutes = 10, Func<RunnerJob, RunnerJob>? set = null)
    {
        RunnerPaths paths = new(folder);
        paths.Create();
        RunnerJob job = new()
        {
            Id = "job",
            Kind = RunnerJobKind.Work,
            SuiteId = "suite",
            ProductId = "product",
            ProductFolder = "App",
            CopyKey = "copy",
            StatusMinutes = minutes,
            ConfirmsPrompts = true,
            Helpers = [new() { Name = "Reviewer", Purpose = "Reviews", Provider = "codex", EngineId = "second" }, new() { Name = "Newer", Purpose = "Unknown", Provider = "newer", EngineId = "third" }],
            HelpsItself = true,
        };
        WorkRunner runner = new(paths, worker.Object, accounts.Object, servers.Object, feed.Object, Mock.Of<IStateFetcher>(), pusher.Object, Mock.Of<IJournalRelay>(), Mock.Of<IImageRelay>(), new QuickTime(speed));
        return runner.Run("registration", client.Object, set?.Invoke(job) ?? job).WaitAsync(TimeSpan.FromSeconds(30));
    }
}
