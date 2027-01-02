namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class LiveAiSessionTests
{
    private readonly FakePromptSession prompt = new();

    private readonly Mock<IEngineSink> sink = new();

    private readonly List<string> statuses = [];

    private readonly List<long> tokens = [];

    private int reads;

    public LiveAiSessionTests()
    {
        sink.Setup(item => item.Status(It.IsAny<string>())).Callback<string>(statuses.Add);
        sink.Setup(item => item.Usage(It.IsAny<long>(), It.IsAny<IReadOnlyList<UsageWindow>>())).Callback<long, IReadOnlyList<UsageWindow>>((used, _) => tokens.Add(used));
    }

    [Fact]
    public async Task WhatIsSaidOnTheWayAreStatusesAndTheAnswerIsTheSummary()
    {
        prompt.Reply(Say("Looking."), Call(), Used(5), Used(7), Answer(WorkAnswer.Done, "Done it."));

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal((EngineOutcomeKind.Completed, "Done it."), (outcome.Kind, outcome.Text));
        Assert.Equal(["Looking."], statuses);
        Assert.Equal([5L, 7L], tokens.Where(used => used > 0));
        sink.Verify(item => item.Accepted());
    }

    [Fact]
    public async Task AMessageTheAiGoesOnWorkingAfterIsAStatusAtOnce()
    {
        bool isReported = false;
        prompt.ReplyWith(_ => Script());

        await Session().Run("work", []);

        Assert.True(isReported);

        IEnumerable<PromptEvent> Script()
        {
            yield return Say("Looking.");
            yield return Call();
            isReported = SpinWait.SpinUntil(() => statuses.Count == 1, Patience);
            yield return Answer(WorkAnswer.Done, "Done it.");
        }
    }

    [Fact]
    public async Task WhatTheConversationDoesNotHoldGoesWithTheFirstPromptAsNotes()
    {
        prompt.Reply(Answer(WorkAnswer.Done, "Done."));

        await Session(notes: ["Earlier we did things."]).Run("first", []);

        FakePrompt given = Assert.Single(prompt.Prompts);
        Assert.Contains("first", given.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Earlier", given.Text, StringComparison.Ordinal);
        Assert.Equal(["Earlier we did things."], given.Notes);
    }

    [Theory]
    [InlineData("cannot", "The key is missing", "The key is missing")]
    [InlineData("unfinished", "Half is left", "Half is left")]
    [InlineData("unfinished", null, "The AI stopped before the work was done.")]
    public async Task WorkThatIsNotDoneIsAFailureWithItsReason(string end, string? reason, string text)
    {
        prompt.Reply(Answer(end, "", reason));

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal((EngineOutcomeKind.Failed, text, null), (outcome.Kind, outcome.Text, outcome.Report));
    }

    [Fact]
    public async Task ARejectedMergeIsAFailureThatIsReportedAsOne()
    {
        prompt.Reply(Answer(WorkAnswer.Rejected, "", "It is secret"));

        EngineOutcome outcome = await Session(new() { MayReject = true }).Run("work", []);

        Assert.Equal((EngineOutcomeKind.Failed, "Rejected: It is secret", "It is secret"), (outcome.Kind, outcome.Text, outcome.Report?.Rejection));
    }

    [Fact]
    public async Task WorkThatMayNotRejectIsNotTakenToHave()
    {
        prompt.Reply(Answer(WorkAnswer.Rejected, "", "It is secret")).Reply(Answer(WorkAnswer.Done, "Done."));

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal((EngineOutcomeKind.Completed, null), (outcome.Kind, outcome.Report?.Rejection));
    }

    [Fact]
    public async Task WhatWasUnderstoodIsToldAtOnceAndWhatRepeatsTheAnswerIsNot()
    {
        prompt.Reply(Say("You want it blue."), Call(), Say("It is blue now."), Answer(WorkAnswer.Done, "It is blue."));
        await Session(confirms: true).Run("work", []);
        Assert.Equal(["You want it blue.", "It is blue now."], statuses);

        statuses.Clear();
        prompt.Reply(Say("You want it red."));
        prompt.Reply(Answer(WorkAnswer.Done, "It is red."));
        Assert.Equal("It is red.", (await Session(confirms: true).Run("more", [])).Text);
        Assert.Equal(["You want it red."], statuses);
    }

    [Fact]
    public async Task WhatTheWorkSaysOfTheChangeIsReported()
    {
        prompt.Reply(new WorkAnswer { End = WorkAnswer.Done, Summary = "Done.", Title = "Sort it", Labels = ["Bug"], Line = "major" });

        EngineOutcome outcome = await Session(new() { Labels = ["Bug", "Idea"], Lines = ["major"] }).Run("work", []);

        Assert.Equal(("Sort it", "major"), (outcome.Report?.Title, outcome.Report?.Line));
        Assert.Equal(["Bug"], outcome.Report?.Labels);
    }

    [Fact]
    public async Task WorkThatEndsWithoutAnAnswerIsAskedForItOnce()
    {
        prompt.Reply("All done.").Reply(Answer(WorkAnswer.Done, "It sorts now."));

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal((EngineOutcomeKind.Completed, "It sorts now."), (outcome.Kind, outcome.Text));
        Assert.Equal(2, prompt.Prompts.Count);
    }

    [Fact]
    public async Task WorkThatNeverSaysHowItEndedIsNotTakenForDone()
    {
        prompt.Reply("All done.").Reply("Really.").Reply("Yes.").Reply("Yes.").Reply("Yes.");

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal((EngineOutcomeKind.Failed, "The AI did not say how the work ended."), (outcome.Kind, outcome.Text));
        Assert.Contains("All done.", statuses);
    }

    [Theory]
    [InlineData(PromptFailureKind.UsageLimit, true, false)]
    [InlineData(PromptFailureKind.RateLimit, true, false)]
    [InlineData(PromptFailureKind.Authentication, false, true)]
    [InlineData(PromptFailureKind.ToolMissing, false, true)]
    [InlineData(PromptFailureKind.Unknown, false, false)]
    public async Task AFailureIsToldByItsKindWhateverItSays(PromptFailureKind kind, bool isLimit, bool isUnavailable)
    {
        DateTimeOffset resets = DateTimeOffset.UnixEpoch.AddDays(1);
        prompt.Fail(new PromptFailure { Kind = kind, Message = "You have hit your usage limit.", ResetsAt = isLimit ? resets : null });

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal((isLimit ? EngineOutcomeKind.LimitReached : EngineOutcomeKind.Failed, isUnavailable), (outcome.Kind, outcome.IsUnavailable));
        Assert.Equal(isLimit ? resets : null, outcome.ResetsAt);
        Assert.Equal(isLimit ? 1 : 0, reads);
        Assert.Single(prompt.Prompts);
    }

    [Fact]
    public async Task ALimitThatDoesNotSayWhenItResetsDoesSoWithTheWindowThatIsFull()
    {
        prompt.Fail(new PromptFailure { Kind = PromptFailureKind.UsageLimit, Message = "No more." });

        EngineOutcome outcome = await Session().Run("work", []);

        Assert.Equal(DateTimeOffset.UnixEpoch.AddDays(7), outcome.ResetsAt);
        sink.Verify(item => item.Usage(0, It.Is<IReadOnlyList<UsageWindow>>(windows => windows.Count == 2)), Times.Once);
    }

    [Fact]
    public async Task WaitingForTheModelIsToldUntilTheAiIsHeardOf()
    {
        List<bool> told = [];
        sink.Setup(item => item.Waiting(It.IsAny<bool>())).Callback<bool>(told.Add);
        prompt.Reply(new PromptWaitingEvent { Ahead = 1 }, new PromptWaitingEvent { Ahead = 0 }, Call(), Answer(WorkAnswer.Done, "Done."));

        await Session().Run("work", []);

        Assert.Equal([true, false], told);
    }

    [Theory]
    [InlineData("unfinished", true)]
    [InlineData("done", false)]
    public async Task ASoftPauseCountsOnlyIfWorkIsLeft(string end, bool isPaused)
    {
        LiveAiSession session = Session();
        TaskCompletionSource begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        prompt.ReplyWith(given => UntilJoined(given, begun, Answer(end, "As far as it went.")));
        Task<EngineOutcome> run = session.Run("work", []);
        await begun.Task.WaitAsync(Patience);

        await session.Pause(false);

        Assert.Equal(isPaused ? EngineOutcomeKind.Paused : EngineOutcomeKind.Completed, (await run.WaitAsync(Patience)).Kind);
        Assert.StartsWith("Pause now", Assert.Single(Assert.Single(prompt.Prompts).Steered), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APromptJoinsWorkUnderWayAndNoneDoesOnceItEnded()
    {
        LiveAiSession session = Session();
        TaskCompletionSource begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        prompt.ReplyWith(given => UntilJoined(given, begun, Answer(WorkAnswer.Done, "Both.")));
        Task<EngineOutcome> run = session.Run("work", []);
        await begun.Task.WaitAsync(Patience);

        await session.Send("and this", []);

        Assert.Equal("Both.", (await run.WaitAsync(Patience)).Text);
        Assert.Equal(["and this"], Assert.Single(prompt.Prompts).Steered);
        await Assert.ThrowsAsync<WorkerException>(() => session.Send("too late", []));
    }

    [Fact]
    public async Task AHardPauseEndsTheWorkAtOnceAndKeepsWhatItUsed()
    {
        LiveAiSession session = Session();
        TaskCompletionSource begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEventSlim stopped = new();
        prompt.ReplyWith(_ => UntilStopped());
        Task<EngineOutcome> run = session.Run("work", []);
        await begun.Task.WaitAsync(Patience);

        Task pausing = session.Pause(true);
        stopped.Set();
        await pausing.WaitAsync(Patience);

        Assert.Equal(EngineOutcomeKind.Paused, (await run.WaitAsync(Patience)).Kind);
        Assert.Equal(9, tokens.Sum());
        await Assert.ThrowsAsync<WorkerException>(() => session.Send("more", []));

        // The fake ends a script only at its end.
        IEnumerable<PromptEvent> UntilStopped()
        {
            yield return Used(9);
            begun.TrySetResult();
            stopped.Wait(Patience);
            yield return Answer(WorkAnswer.Done, "Done.");
        }
    }

    [Fact]
    public async Task APauseBeforeTheWorkBeganLeavesTheAiUnasked()
    {
        LiveAiSession session = Session();
        await session.Pause(true);

        Assert.Equal(EngineOutcomeKind.Paused, (await session.Run("work", []).WaitAsync(Patience)).Kind);
        Assert.Empty(prompt.Prompts);
    }

    [Theory]
    [InlineData(true, "No more credit.", 1)]
    [InlineData(false, "Both done.", 2)]
    public async Task WorkBegunAfterTheAnswerIsNotCoveredByIt(bool isFailed, string text, int prompts)
    {
        Mock<IPromptSession> session = new();
        List<Action<PromptEvent>> watchers = [];
        int asked = 0;
        session.Setup(item => item.State).Returns(PromptSessionState.Waiting);
        session.Setup(item => item.Watch(It.IsAny<Action<PromptEvent>>())).Callback<Action<PromptEvent>>(watchers.Add).Returns(Mock.Of<IDisposable>());
        session.Setup(item => item.Request(It.IsAny<string>(), It.IsAny<PromptRequestOptions>(), It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            if (++asked == 2)
            {
                return Done("Both done.");
            }

            Tell(new PromptToolCallEvent { Id = "1", Server = "liveai", Name = "respond", Work = "first" });
            Tell(Call() with { Work = "second" });
            if (isFailed)
            {
                Tell(new PromptFailureEvent { Failure = new() { Kind = PromptFailureKind.Unknown, Message = "No more credit." }, Work = "second" });
            }

            return Done("First done.");
        });
        LiveAiSession work = new(session.Object, sink.Object, [], new(), _ => Task.FromResult<IReadOnlyList<UsageWindow>?>(null), () => { });

        EngineOutcome outcome = await work.Run("work", []);

        Assert.Equal((isFailed ? EngineOutcomeKind.Failed : EngineOutcomeKind.Completed, text, prompts), (outcome.Kind, outcome.Text, asked));

        string Done(string summary)
            => JsonSerializer.Serialize(new WorkAnswer { End = WorkAnswer.Done, Summary = summary }, DevJson.Options);

        void Tell(PromptEvent value)
            => watchers.ForEach(watcher => watcher(value));
    }

    [Fact]
    public async Task ATaskHandedToAHelperIsToldOfAndHowItEnded()
    {
        List<HelperTask> handed = [];
        sink.Setup(item => item.Handed(It.IsAny<HelperTask>())).Callback<HelperTask>(handed.Add);
        prompt.Reply(
            Say("Asking."),
            Hand("1", """{"task":" Review it ","helper":"Reviewer"}"""),
            new PromptToolResultEvent { Id = "1", Output = "Fine." },
            Hand("2", """{"task":"Look"}"""),
            new PromptToolResultEvent { Id = "2", Output = "No helper.", IsError = true },
            Hand("3", """{"task":"Search","background":true}"""),
            new PromptToolResultEvent { Id = "3", Output = "Started task-7 in the background: more." },
            new PromptTaskEvent { Id = "task-7", Description = "Search", IsHelper = true, Outcome = PromptTaskOutcome.Stopped },
            Hand("4", """{"task":"Early","background":true}"""),
            new PromptTaskEvent { Id = "task-8", Description = "Early", IsHelper = true, Outcome = PromptTaskOutcome.Finished },
            new PromptToolResultEvent { Id = "4", Output = "Started task-8 in the background: more." },
            Hand("5", "{}"),
            Answer(WorkAnswer.Done, "Done."));

        await Session().Run("work", []);

        Assert.Equal(
            [
                ("1", "Reviewer", "Review it", HelperState.Working), ("1", "Reviewer", "Review it", HelperState.Done),
                ("2", null, "Look", HelperState.Working), ("2", null, "Look", HelperState.Failed),
                ("3", null, "Search", HelperState.Working), ("3", null, "Search", HelperState.Stopped),
                ("4", null, "Early", HelperState.Working), ("4", null, "Early", HelperState.Done),
            ],
            handed.Select(task => (task.Id, task.Name, task.Text, task.State)));
        Assert.Equal("No helper.", handed[3].Problem);
        Assert.Equal(["Asking."], statuses);
    }

    private TimeSpan Patience { get; } = TimeSpan.FromSeconds(20);

    private LiveAiSession Session(WorkAsks? asks = null, IReadOnlyList<string>? notes = null, bool confirms = false)
        => new(prompt, sink.Object, notes ?? [], asks ?? new(), _ =>
        {
            reads++;
            return Task.FromResult<IReadOnlyList<UsageWindow>?>([new() { Name = "Session", Percent = 20 }, new() { Name = "Week", Percent = 100, Resets = DateTimeOffset.UnixEpoch.AddDays(7) }]);
        }, () => { }, confirms);

    private PromptEvent Say(string text)
        => new PromptMessageEvent { Text = text };

    private PromptEvent Call()
        => new PromptToolCallEvent { Id = "call", Name = "shell" };

    private PromptEvent Hand(string id, string input)
        => new PromptToolCallEvent { Id = id, Server = "liveai", Name = "delegate", Input = JsonElement.Parse(input) };

    private PromptEvent Used(long output)
        => new PromptUsageEvent { Usage = new() { OutputTokens = output } };

    private PromptEvent Answer(string end, string summary, string? reason = null)
        => Say(JsonSerializer.Serialize(new WorkAnswer { End = end, Summary = summary, Reason = reason }, DevJson.Options));

    private IEnumerable<PromptEvent> UntilJoined(FakePrompt given, TaskCompletionSource begun, PromptEvent last)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (given.Steered.Count == 0 && waited.Elapsed < Patience)
        {
            yield return new PromptDeltaEvent { Text = "" };
            begun.TrySetResult();
            Thread.Sleep(20);
        }

        yield return last;
    }
}

/// <summary>What the scripts of these tests are put together with.</summary>
internal static class ScriptedEvents
{
    extension(PromptEvent value)
    {
        /// <summary>The event as a script of its own.</summary>
        /// <returns>The script.</returns>
        public IEnumerable<PromptEvent> Yield()
            => [value];
    }
}
