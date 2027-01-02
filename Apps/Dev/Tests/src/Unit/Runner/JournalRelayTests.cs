namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner taking what its AI asks of journals to Dev.</summary>
public sealed class JournalRelayTests
{
    private readonly Mock<ILocalWorker> worker = new();

    private readonly Mock<IDevClient> client = new();

    private readonly JournalCall call = new() { Id = "call", Action = JournalAction.Read };

    private JournalRelay Relay => new(worker.Object);

    [Fact]
    public async Task TheAnswerOfDevReachesTheWorker()
    {
        JournalAnswer answer = new() { Text = "line (0 of 50 notes)" };
        client.Setup(item => item.Send(new UseJournal { JobId = "job", Call = call }, It.IsAny<CancellationToken>())).ReturnsAsync(answer);

        await Relay.Pass(client.Object, "job", call);

        worker.Verify(item => item.Send(new AnswerJournal { CallId = "call", Answer = answer }, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ARefusedRequestIsToldToTheAi()
    {
        client.Setup(item => item.Send(It.IsAny<UseJournal>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("No."));

        await Relay.Pass(client.Object, "job", call);

        worker.Verify(item => item.Send(new AnswerJournal { CallId = "call", Answer = new() { Problem = "No." } }, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(ProviderKind.Claude)]
    [InlineData(ProviderKind.Local)]
    public async Task ACallIsPassedOnWhileTheQuestionIsAskedOnAnyEngine(ProviderKind provider)
    {
        TaskCompletionSource<EngineAnswer> answer = new();
        ScriptedFeed feed = new(new WorkerEvent { Number = 1, JobId = "job", Kind = WorkerEventKind.Journal, Journal = call });
        List<string?> told = [];
        worker.Setup(item => item.Send(It.IsAny<IRequest<EngineAnswer>>(), It.IsAny<CancellationToken>())).Returns(answer.Task);

        EngineAnswer said = await feed.Ask(
            worker.Object,
            new AskEngine { Engine = new() { EngineId = "engine", Provider = provider, IsOnePromptAtATime = true }, Prompt = "", Instructions = "" },
            new() { EngineId = "engine", Provider = provider, IsOnePromptAtATime = true },
            "job",
            (waits, _) =>
            {
                told.Add(waits);
                return Task.CompletedTask;
            },
            (asked, _) =>
            {
                answer.SetResult(new() { Text = asked.Id });
                return Task.CompletedTask;
            });

        Assert.Equal("call", said.Text);
        Assert.Empty(told);
    }
}
