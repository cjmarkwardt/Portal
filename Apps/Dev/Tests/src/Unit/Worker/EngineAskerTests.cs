namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class EngineAskerTests
{
    private readonly Mock<IEngine> engine = new();

    private readonly Mock<IEngineSession> session = new();

    private readonly AskEngine question = new() { Engine = new() { EngineId = "engine", Provider = ProviderKind.Claude }, Prompt = "Which?", Instructions = "Briefly." };

    private EngineTask? task;

    [Theory]
    [InlineData(true, "This one.", "This one.", null)]
    [InlineData(false, "Signed out.", "", "Signed out.")]
    [InlineData(false, "", "", "The AI did not answer.")]
    public async Task AQuestionOfNoChangeIsAnsweredAndNothingOfItKept(bool isAnswered, string said, string text, string? problem)
    {
        engine.Setup(item => item.Open(It.IsAny<EngineTask>(), It.IsAny<IEngineSink>(), default))
            .Callback<EngineTask, IEngineSink, CancellationToken>((asked, sink, _) =>
            {
                task = asked;
                sink.Usage(3, []);
                sink.Usage(4, [new() { Name = "Session", Percent = 10 }]);
            })
            .ReturnsAsync(session.Object);
        session.Setup(item => item.Run("Which?", It.IsAny<IReadOnlyList<JobAttachment>>(), default))
            .ReturnsAsync(new EngineOutcome { Kind = isAnswered ? EngineOutcomeKind.Completed : EngineOutcomeKind.Failed, Text = said });

        EngineAnswer answer = await new EngineAsker(engine.Object).Ask(question);

        Assert.Equal((text, problem, 7L), (answer.Text, answer.Problem, answer.Tokens));
        Assert.Single(answer.Windows);
        Assert.Equal((EngineTaskKind.Question, "Briefly.", (IWorkEnvironment?)null), (task!.Kind, task.Instructions, task.Environment));
        session.Verify(item => item.DisposeAsync(), Times.Once());
        engine.Verify(item => item.Forget(task.ChangeId, default), Times.Once());
    }

    [Fact]
    public async Task AQuestionThatMayUseTheWebIsAHelpOne()
    {
        engine.Setup(item => item.Open(It.IsAny<EngineTask>(), It.IsAny<IEngineSink>(), default))
            .Callback<EngineTask, IEngineSink, CancellationToken>((asked, _, _) => task = asked)
            .ReturnsAsync(session.Object);
        session.Setup(item => item.Run("Which?", It.IsAny<IReadOnlyList<JobAttachment>>(), default))
            .ReturnsAsync(new EngineOutcome { Kind = EngineOutcomeKind.Completed, Text = "That one." });

        await new EngineAsker(engine.Object).Ask(question with { AllowsWeb = true });

        Assert.Equal((EngineTaskKind.Help, (IWorkEnvironment?)null), (task!.Kind, task.Environment));
    }
}
