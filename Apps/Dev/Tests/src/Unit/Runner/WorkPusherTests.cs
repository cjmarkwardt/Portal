namespace Markwardt.Portal.Dev.Tests;

/// <summary>Sending work with its large files.</summary>
public sealed class WorkPusherTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task APushWhoseLargeFilesDevNoLongerKnowsOfIsSentOnceMore(int refusals, bool arrives)
    {
        Mock<ILocalWorker> worker = new();
        worker.Setup(item => item.Send(It.IsAny<IRequest<PushMade>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new PushMade { ProductId = "product", Commit = new string('a', 40), Size = 5 });
        Mock<IDevClient> client = new();
        int pushed = 0;
        int asked = 0;
        client.Setup(item => item.Write<PushReceived>(It.IsAny<string>(), It.IsAny<string>(), 5, It.IsAny<Func<long, int, CancellationToken, Task<ReadOnlyMemory<byte>>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                pushed++;
                return new PushReceived { Wanted = [new() { Id = new string('b', 64), Size = 9 }] };
            });
        client.Setup(item => item.Write<Done>(It.IsAny<string>(), It.IsAny<string>(), 9, It.IsAny<Func<long, int, CancellationToken, Task<ReadOnlyMemory<byte>>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ++asked > refusals ? new Done() : throw new HttpRequestException("The file was not found.", null, HttpStatusCode.NotFound));
        MakePush request = new() { Suite = new() { Id = "suite", Location = "folder" }, ChangeId = "change" };

        Exception? failed = await Record.ExceptionAsync(() => new WorkPusher(worker.Object).Push(client.Object, "job", request));

        Assert.Equal((arrives, 2), (failed is null, pushed));
    }
}
