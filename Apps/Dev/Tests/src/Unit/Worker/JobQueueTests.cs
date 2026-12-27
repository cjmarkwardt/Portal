namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class JobQueueTests
{
    private readonly Mock<IDataFiles> files = new();

    private readonly Mock<IEventLog> events = new();

    private readonly Mock<ISettingsStore> settings = new();

    private readonly Mock<IJobRunner> runner = new();

    private readonly List<string> started = [];

    private readonly TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public JobQueueTests()
    {
        files.Setup(item => item.List(It.IsAny<string>())).Returns([]);
        settings.Setup(item => item.Current).Returns(new WorkerSettings { MaxConcurrent = 3 });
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
    public async Task LocalModelWorkRunsOneAtATimeAndOneChangeDoesOneThing()
    {
        JobQueue queue = Queue();

        await queue.Add(Job("a", "c1", ProviderKind.Local));
        await queue.Add(Job("b", "c2", ProviderKind.Local));
        await queue.Add(Job("c", "c3", ProviderKind.Claude));
        await queue.Add(Job("d", "c3", ProviderKind.Claude));
        await Wait(() => started.Count == 2);

        Assert.Equal(["a", "c"], started.Order());
        Assert.Equal((2, 2), queue.Count("s1"));
        finish.SetResult();
        await Wait(() => started.Count == 4);
    }

    [Fact]
    public async Task AScriptThatHadStartedIsNotRunAgainAfterARestart()
    {
        JobRecord script = new() { Script = new RunScript { JobId = "x", Suite = new SuiteRef { Id = "s1", Location = "l" }, Product = Product(), Tree = new TreeRef { ProductId = "p" }, Script = "a.cs", LineName = "n", OutputFolder = "o" }, IsStarted = true };
        files.Setup(item => item.List("jobs")).Returns(["jobs/x.json"]);
        files.Setup(item => item.Read<JobRecord>("jobs/x.json")).Returns(script);

        await Queue().Resume();

        events.Verify(item => item.Add(It.Is<WorkerEvent>(end => end.Kind == WorkerEventKind.Finished && !end.Success)), Times.Once);
        files.Verify(item => item.Delete("jobs/x.json"));
        Assert.Empty(started);
    }

    private JobQueue Queue()
        => new(files.Object, events.Object, settings.Object, _ => runner.Object);

    private ProductSource Product()
        => new() { ProductId = "p", Name = "app", LineId = "l" };

    private JobRecord Job(string id, string change, ProviderKind provider)
        => new() { Work = new StartJob { JobId = id, Kind = JobKind.Work, Suite = new SuiteRef { Id = "s1", Location = "l" }, ChangeId = change, Product = Product(), Engine = new EngineSpec { EngineId = "e", Provider = provider }, Prompt = "p", Instructions = "" } };

    private async Task Wait(Func<bool> met)
    {
        for (int attempt = 0; attempt < 500 && !met(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(met());
    }
}
