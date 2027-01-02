namespace Markwardt.Portal.Dev.Tests;

/// <summary>Following a job whose worker stops on the way.</summary>
public sealed class WorkerFeedTests
{
    private readonly Mock<ILocalWorker> worker = new();

    [Fact]
    public async Task AWorkerThatStoppedIsAskedAgain()
    {
        WorkerEvent completed = new() { Number = 1, JobId = "job", Kind = WorkerEventKind.Completed };
        worker.SetupSequence(item => item.Send(It.IsAny<IRequest<WorkerEvents>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("The connection was closed."))
            .ReturnsAsync(new WorkerEvents { Events = [completed] });

        IReadOnlyList<WorkerEvent> told = await new WorkerFeed(worker.Object).Next("job");

        Assert.Equal(completed, Assert.Single(told));
    }

    [Fact]
    public async Task OneThatDoesNotComeBackIsGivenUp()
    {
        worker.Setup(item => item.Send(It.IsAny<IRequest<WorkerEvents>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("The local worker did not start."));

        await Assert.ThrowsAsync<IOException>(() => new WorkerFeed(worker.Object).Next("job"));
    }
}
