namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class WorkJobTests
{
    private readonly Mock<ISandbox> sandbox = new();

    private readonly Mock<ICopyStore> copies = new();

    private readonly Mock<IJobFiles> jobFiles = new();

    private readonly Mock<IEngine> engine = new();

    private readonly TaskCompletionSource preparing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly SuiteSpace space = new() { Suite = new SuiteRef { Id = "s1", Location = "l" }, Machine = Mock.Of<IMachine>(), Root = "r", Gate = new SemaphoreSlim(1, 1) };

    public WorkJobTests()
    {
        copies.Setup(item => item.Ensure(It.IsAny<SuiteSpace>(), It.IsAny<string>(), It.IsAny<ProductSource>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChangeCopy { ChangeId = "c", ProductId = "p", Name = "app", LineId = "l", Root = "r" });
        jobFiles.Setup(item => item.Uses(It.IsAny<SuiteSpace>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ProductSource>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<IUsedFolders>(item => item.Folders == new List<UsedFolder>()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APauseWhileTheEnvironmentIsPreparedStopsAtOnce(bool hard)
    {
        sandbox.Setup(item => item.Open(It.IsAny<SuiteRef>(), It.IsAny<CancellationToken>())).ReturnsAsync(space);
        sandbox.Setup(item => item.Enter(It.IsAny<EnvironmentSpec>(), It.IsAny<CancellationToken>()))
            .Returns<EnvironmentSpec, CancellationToken>(async (_, cancellation) =>
            {
                preparing.SetResult();
                await Task.Delay(Timeout.Infinite, cancellation);
                return Mock.Of<IWorkEnvironment>();
            });

        Assert.Equal(WorkerEventKind.Paused, await PauseWhilePreparing(hard));
        engine.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task APauseDoesNotWaitForTheMachineToStart()
    {
        sandbox.Setup(item => item.Open(It.IsAny<SuiteRef>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                preparing.SetResult();
                return new TaskCompletionSource<SuiteSpace>().Task;
            });

        Assert.Equal(WorkerEventKind.Paused, await PauseWhilePreparing(true));
    }

    private async Task<WorkerEventKind> PauseWhilePreparing(bool hard)
    {
        TimeSpan soon = TimeSpan.FromSeconds(10);
        using CancellationTokenSource stop = new();
        JobRecord record = new() { Work = new StartJob { JobId = "j", Kind = JobKind.Work, Suite = space.Suite, ChangeId = "c", Product = new ProductSource { ProductId = "p", Name = "app", LineId = "l" }, Engine = new EngineSpec { EngineId = "e", Provider = ProviderKind.Claude }, Prompt = "p", Instructions = "" } };
        JobContext context = new(record, Mock.Of<IEventLog>(), Mock.Of<IDataFiles>(), stop);
        Task<WorkerEvent> run = new WorkJob(sandbox.Object, copies.Object, jobFiles.Object, engine.Object, Mock.Of<IJournalDesk>()).Run(context, stop.Token);
        await preparing.Task.WaitAsync(soon);

        await context.Pause(hard);

        return (await run.WaitAsync(soon)).Kind;
    }
}
