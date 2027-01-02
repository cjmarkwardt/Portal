namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class JobQueueTests
{
    private readonly Mock<IDataFiles> files = new();

    private readonly Mock<IEventLog> events = new();

    private readonly Mock<IJobRunner> runner = new();

    private readonly List<string> started = [];

    private readonly TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public JobQueueTests()
    {
        files.Setup(item => item.List(It.IsAny<string>())).Returns([]);
        runner.Setup(item => item.Run(It.IsAny<IJobContext>(), It.IsAny<CancellationToken>()))
            .Returns<IJobContext, CancellationToken>(async (context, cancellation) =>
            {
                lock (started)
                {
                    started.Add(context.Record.Id);
                }

                await finish.Task.WaitAsync(cancellation);
                return new WorkerEvent { Number = 0, JobId = context.Record.Id, Kind = WorkerEventKind.Completed };
            });
    }

    [Fact]
    public async Task WorkOnALocalModelRunsTogetherAndOneChangeDoesOneThing()
    {
        JobQueue queue = Queue();

        await queue.Add(Job("a", "c1", ProviderKind.Local));
        await queue.Add(Job("b", "c2", ProviderKind.Local));
        await queue.Add(Job("c", "c3", ProviderKind.Claude));
        await queue.Add(Job("d", "c3", ProviderKind.Claude));
        await Wait(() => started.Count == 3);

        Assert.Equal(["a", "b", "c"], started.Order());
        Assert.Equal((3, 1), queue.Count(new SuiteRef { Id = "s1", Location = "l" }));
        finish.SetResult();
        await Wait(() => started.Count == 4);
    }

    [Fact]
    public async Task AScriptThatHadStartedIsNotRunAgainAfterARestart()
    {
        JobRecord script = new() { Script = new RunScript { JobId = "x", Suite = new SuiteRef { Id = "s1", Location = "l" }, ProductId = "p", Name = "App", Folder = "f", Uses = [], Script = "a.cs", OutputFolder = "o" }, IsStarted = true };
        files.Setup(item => item.List("jobs")).Returns(["jobs/x.json"]);
        files.Setup(item => item.Read<JobRecord>("jobs/x.json")).Returns(script);

        await Queue().Resume();

        events.Verify(item => item.Add(It.Is<WorkerEvent>(end => end.Kind == WorkerEventKind.Finished && !end.Success)), Times.Once);
        files.Verify(item => item.Delete("jobs/x.json"));
        Assert.Empty(started);
    }

    [Fact]
    public async Task WorkTakenUpKeepsWhatItHadWritten()
    {
        JobRecord work = Job("x", "c1", ProviderKind.Claude);
        work.IsStarted = work.IsPrompted = true;
        files.Setup(item => item.List("jobs")).Returns(["jobs/x.json"]);
        files.Setup(item => item.Read<JobRecord>("jobs/x.json")).Returns(work);

        await Queue().Resume();
        await Wait(() => started.Count == 1);

        Assert.Equal(("Continue the work where it stopped.", true), (work.Work!.Prompt, work.Work.KeepsUnsent));
    }

    [Fact]
    public void JobsNobodyFollowsAreDropped()
    {
        files.Setup(item => item.List("jobs")).Returns(["jobs/x.json", "jobs/y.json"]);

        Queue().Discard();

        files.Verify(item => item.Delete(It.IsAny<string>()), Times.Exactly(2));
    }

    [Fact]
    public async Task WorkWaitsWhileThereIsNoMemoryForItExceptOneAtATime()
    {
        long gigabyte = 1024L * 1024 * 1024;
        MemoryUse use = new(7 * gigabyte, 8 * gigabyte);
        Mock<IMemoryGauge> gauge = new();
        gauge.Setup(item => item.Read(It.IsAny<CancellationToken>())).ReturnsAsync(() => use);
        JobQueue queue = Queue(gauge.Object);

        await queue.Add(Job("a", "c1", ProviderKind.Claude));
        await queue.Add(Job("b", "c2", ProviderKind.Claude));
        await Wait(() => started.Count == 1);
        await Wait(() => events.Invocations.Any(call => call.Arguments[0] is WorkerEvent { JobId: "b", Kind: WorkerEventKind.Queued, Text: "Waiting for memory" }));

        Assert.Equal(["a"], started);
        finish.SetResult();
        await Wait(() => started.Count == 2);
    }

    [Fact]
    public async Task WhatWaitsStartsByPriorityThenAge()
    {
        Mock<IMemoryGauge> gauge = new();
        gauge.Setup(item => item.Read(It.IsAny<CancellationToken>())).ReturnsAsync(new MemoryUse(1, 1));
        JobQueue queue = Queue(gauge.Object);
        await queue.Add(Job("first", "c1", ProviderKind.Claude));
        await queue.Add(Job("cycle", "c2", ProviderKind.Claude, 2));
        await queue.Add(Job("queued", "c3", ProviderKind.Claude, 1));
        await queue.Add(Job("merge", "c4", ProviderKind.Claude));
        await Wait(() => started.Count == 1);

        finish.SetResult();
        await Wait(() => started.Count == 4);

        Assert.Equal(["first", "merge", "queued", "cycle"], started);
    }

    private JobQueue Queue(IMemoryGauge? gauge = null)
        => new(files.Object, events.Object, _ => runner.Object, gauge: gauge);

    private ProductSource Product()
        => new() { ProductId = "p", Name = "app", LineId = "l" };

    private JobRecord Job(string id, string change, ProviderKind provider, int priority = 0)
        => new() { Work = new StartJob { JobId = id, Kind = JobKind.Work, Suite = new SuiteRef { Id = "s1", Location = "l" }, ChangeId = change, Product = Product(), Engine = new EngineSpec { EngineId = "e", Provider = provider }, Prompt = "p", Instructions = "", Priority = priority } };

    private async Task Wait(Func<bool> met)
    {
        for (int attempt = 0; attempt < 500 && !met(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(met());
    }
}
