namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class LiveAiSessionTests
{
    private readonly Mock<Markwardt.LiveAi.IPromptSession> prompt = new();

    private readonly Mock<IEngineSink> sink = new();

    private IObserver<Markwardt.LiveAi.PromptEvent>? watcher;

    public LiveAiSessionTests()
        => prompt.Setup(item => item.Subscribe(It.IsAny<IObserver<Markwardt.LiveAi.PromptEvent>>()))
            .Callback<IObserver<Markwardt.LiveAi.PromptEvent>>(observer => watcher = observer)
            .Returns(Mock.Of<IDisposable>());

    [Fact]
    public async Task MessagesBeforeTheLastAreStatusesAndTheLastIsTheSummary()
    {
        Answer(Say("Looking."), Say("Done it."));

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal(EngineOutcomeKind.Completed, outcome.Kind);
        Assert.Equal("Done it.", outcome.Text);
        sink.Verify(item => item.Status("Looking."), Times.Once);
        sink.Verify(item => item.Accepted());
    }

    [Fact]
    public async Task AMessageTheAiGoesOnWorkingAfterIsAStatusAtOnce()
    {
        List<int> reported = [];
        int count = 0;
        sink.Setup(item => item.Status(It.IsAny<string>())).Callback(() => count++);
        prompt.Setup(item => item.Send(It.IsAny<object>(), It.IsAny<Markwardt.LiveAi.PromptSendOptions>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                foreach (Markwardt.LiveAi.PromptEvent item in (Markwardt.LiveAi.PromptEvent[])[Working(), Say("Looking."), Call(), Call(), Say("Done it."), Waiting()])
                {
                    Emit(item);
                    reported.Add(count);
                }

                return Task.CompletedTask;
            });

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal([0, 0, 1, 1, 1, 1], reported);
        Assert.Equal("Done it.", outcome.Text);
        sink.Verify(item => item.Status("Looking."), Times.Once);
    }

    [Fact]
    public async Task AMessageNothingIsSaidAfterIsStillTheSummary()
    {
        Answer(Say("All done."), Call());

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal("All done.", outcome.Text);
        sink.Verify(item => item.Status("All done."), Times.Once);
    }

    [Fact]
    public async Task HistoryIsGivenOnceBeforeTheFirstPrompt()
    {
        List<object> sent = [];
        Answer(sent, Say("ok"));
        LiveAiSession session = Session("Earlier we did things.");

        await session.Run("first", []);
        await session.Run("second", []);

        Assert.Contains("Earlier we did things.", (string)sent[0]);
        Assert.Equal("second", sent[1]);
    }

    [Fact]
    public async Task SayingItCannotIsARefusal()
    {
        Answer(Say("I tried.\nCANNOT: the key is missing"));

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal((EngineOutcomeKind.Failed, "the key is missing", true), (outcome.Kind, outcome.Text, outcome.IsRefusal));
    }

    [Theory]
    [InlineData("CANNOT: none")]
    [InlineData("CANNOT: N/A.")]
    [InlineData("CANNOT: nothing (all of it works)")]
    [InlineData("**Done.**\nCANNOT: -")]
    public async Task SayingThereIsNothingItCannotDoIsNotARefusal(string answer)
    {
        Answer(Say($"Done it.\n{answer}"));

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal(EngineOutcomeKind.Completed, outcome.Kind);
        Assert.DoesNotContain("CANNOT", outcome.Text);
    }

    [Theory]
    [InlineData("You have hit your usage limit.", true)]
    [InlineData("The process ended.", false)]
    public async Task AFailureAtALimitIsToldApart(string message, bool isLimit)
    {
        Answer(new Markwardt.LiveAi.PromptFailureEvent { Message = message });

        Assert.Equal(isLimit ? EngineOutcomeKind.LimitReached : EngineOutcomeKind.Failed, (await Session().Run("work", [])).Kind);
    }

    [Theory]
    [InlineData("You have hit your usage limit.", 1)]
    [InlineData("The process ended.", 0)]
    public async Task EveryLimitIsReadAnewWhenWorkIsRefusedAtOne(string message, int reads)
    {
        int read = 0;
        IReadOnlyList<UsageWindow> fresh = [new() { Name = "Week (Fable)", Percent = 100, Scope = "Fable" }];
        Answer(new Markwardt.LiveAi.PromptFailureEvent { Message = message });
        LiveAiSession session = new(prompt.Object, sink.Object, null, false, () => Task.CompletedTask, _ =>
        {
            read++;
            return Task.FromResult<IReadOnlyList<UsageWindow>?>(fresh);
        });

        await session.Run("work", []);

        Assert.Equal(reads, read);
        sink.Verify(item => item.Usage(0, fresh), Times.Exactly(reads));
    }

    [Theory]
    [InlineData("Stopped half way.\nPAUSED", true)]
    [InlineData("All of it is done.", false)]
    public async Task ASoftPauseCountsOnlyIfWorkIsLeft(string answer, bool isPaused)
    {
        LiveAiSession session = Session();
        prompt.Setup(item => item.Send(It.IsAny<object>(), It.IsAny<Markwardt.LiveAi.PromptSendOptions>(), It.IsAny<CancellationToken>()))
            .Returns<object, Markwardt.LiveAi.PromptSendOptions?, CancellationToken>(async (text, _, _) =>
            {
                if ((string)text == "work")
                {
                    Emit(Working());
                    await session.Pause(false);
                    Emit(Say(answer));
                    Emit(Waiting());
                }
            });

        Assert.Equal(isPaused ? EngineOutcomeKind.Paused : EngineOutcomeKind.Completed, (await session.Run("work", [])).Kind);
    }

    [Fact]
    public async Task AHardPauseInterrupts()
    {
        LiveAiSession session = Session();
        prompt.Setup(item => item.Interrupt(It.IsAny<CancellationToken>())).ReturnsAsync(true).Callback(() => Emit(Waiting()));
        prompt.Setup(item => item.Send(It.IsAny<object>(), It.IsAny<Markwardt.LiveAi.PromptSendOptions>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                Emit(Working());
                await session.Pause(true);
            });

        Assert.Equal(EngineOutcomeKind.Paused, (await session.Run("work", [])).Kind);
        prompt.Verify(item => item.Interrupt(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AHardPauseDoesNotWaitForAnAiThatDoesNotStop()
    {
        LiveAiSession session = Session();
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        prompt.Setup(item => item.Interrupt(It.IsAny<CancellationToken>())).Returns(new TaskCompletionSource<bool>().Task);
        prompt.Setup(item => item.Send(It.IsAny<object>(), It.IsAny<Markwardt.LiveAi.PromptSendOptions>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                Emit(Working());
                sent.SetResult();
                return Task.CompletedTask;
            });
        Task<EngineOutcome> run = session.Run("work", []);
        await sent.Task;

        await session.Pause(true).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(EngineOutcomeKind.Paused, (await run.WaitAsync(TimeSpan.FromSeconds(10))).Kind);
    }

    private LiveAiSession Session(string? history = null)
        => new(prompt.Object, sink.Object, history, false, () => Task.CompletedTask);

    private void Answer(params Markwardt.LiveAi.PromptEvent[] events)
        => Answer([], events);

    private void Answer(List<object> sent, params Markwardt.LiveAi.PromptEvent[] events)
        => prompt.Setup(item => item.Send(It.IsAny<object>(), It.IsAny<Markwardt.LiveAi.PromptSendOptions>(), It.IsAny<CancellationToken>()))
            .Callback<object, Markwardt.LiveAi.PromptSendOptions?, CancellationToken>((text, _, _) =>
            {
                sent.Add(text);
                Emit(Working());

                foreach (Markwardt.LiveAi.PromptEvent item in events)
                {
                    Emit(item);
                }

                Emit(Waiting());
            })
            .Returns(Task.CompletedTask);

    private void Emit(Markwardt.LiveAi.PromptEvent item)
        => watcher!.OnNext(item);

    private Markwardt.LiveAi.PromptEvent Say(string text)
        => new Markwardt.LiveAi.PromptMessageEvent { Text = text };

    private Markwardt.LiveAi.PromptEvent Call()
        => new Markwardt.LiveAi.PromptToolCallEvent { Id = "call", Name = "shell", Input = "{}" };

    private Markwardt.LiveAi.PromptEvent Working()
        => new Markwardt.LiveAi.PromptStateEvent { State = Markwardt.LiveAi.PromptSessionState.Responding };

    private Markwardt.LiveAi.PromptEvent Waiting()
        => new Markwardt.LiveAi.PromptStateEvent { State = Markwardt.LiveAi.PromptSessionState.Waiting };
}
