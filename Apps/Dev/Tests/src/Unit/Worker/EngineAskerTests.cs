namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class EngineAskerTests
{
    private readonly Mock<IEngine> engine = new();

    private readonly AnswerShape shape = new() { Schema = JsonElement.Parse("{}") };

    private readonly Mock<IEventLog> events = new();

    private EngineTask? task;

    [Theory]
    [InlineData(true, "Help")]
    [InlineData(false, "Question")]
    public async Task AQuestionOfNoChangeIsAskedInItsShapeWithoutFiles(bool web, string kind)
    {
        EngineAnswer said = new() { Text = "{}", Tokens = 7 };
        Answer(said);

        EngineAnswer answer = await new EngineAsker(engine.Object, events.Object).Ask(Question(null) with { AllowsWeb = web });

        Assert.Same(said, answer);
        Assert.Equal((Enum.Parse<EngineTaskKind>(kind), "Briefly.", (IWorkEnvironment?)null), (task!.Kind, task.Instructions, task.Environment));
        engine.Verify(item => item.Ask(It.IsAny<EngineTask>(), "Which?", shape, It.IsAny<Action<bool>>(), default), Times.Once);
    }

    [Theory]
    [InlineData("job", 2)]
    [InlineData(null, 0)]
    public async Task AQuestionThatWaitsForTheModelSaysSoToWhoeverFollowsIt(string? jobId, int told)
    {
        List<WorkerEvent> said = [];
        events.Setup(item => item.Add(It.IsAny<WorkerEvent>())).Callback<WorkerEvent>(said.Add).Returns(Task.CompletedTask);
        Answer(new(), true, false);

        await new EngineAsker(engine.Object, events.Object).Ask(Question(jobId));

        Assert.Equal(told, said.Count);
        Assert.All(said, item => Assert.Equal(jobId, item.JobId));
        if (told > 0)
        {
            Assert.Equal([(WorkerEventKind.Queued, "Waiting for the local model"), (WorkerEventKind.Started, "")], said.Select(item => (item.Kind, item.Text)));
        }
    }

    private AskEngine Question(string? jobId)
        => new() { Engine = new() { EngineId = "engine", Provider = ProviderKind.Claude }, Prompt = "Which?", Instructions = "Briefly.", Shape = shape, JobId = jobId };

    private void Answer(EngineAnswer answer, params bool[] waits)
        => engine.Setup(item => item.Ask(It.IsAny<EngineTask>(), It.IsAny<string>(), It.IsAny<AnswerShape>(), It.IsAny<Action<bool>>(), It.IsAny<CancellationToken>()))
            .Callback<EngineTask, string, AnswerShape?, Action<bool>?, CancellationToken>((asked, _, _, waiting, _) =>
            {
                task = asked;
                foreach (bool isWaiting in waits)
                {
                    waiting!(isWaiting);
                }
            })
            .ReturnsAsync(answer);
}
