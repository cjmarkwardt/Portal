namespace Markwardt.Portal.Dev.Tests;

/// <summary>What is said to a mission's planner, the brief it keeps of that, and who sees what of a mission.</summary>
public sealed class CyclePlannerTests
{
    private static Task Say(Rig rig, string mission, string text, string user = "developer", params string[] quotes)
        => rig.Send(user, new AskPlanner { CycleId = mission, Text = text, QuoteIds = quotes });

    private static string Brief(string text)
        => JsonSerializer.Serialize(new { brief = text });

    private static RigJob Answering(Rig rig)
        => rig.Runner.Jobs.Last(job => job.Kind == JobKind.Chat);

    [Fact]
    public async Task WhatIsSaidIsAnsweredAndInTheBriefBeforeTheNextPick()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(message: "Only tests.");
        await rig.Runner.Take();
        Assert.Contains("> Only tests.", Answering(rig).Prompt, StringComparison.Ordinal);

        await rig.Tick();
        RigJob notes = rig.Planned(JobKind.Brief);
        Assert.Equal(RunnerJobKind.Ask, notes.Handed.Kind);
        Assert.Contains("> Only tests.", notes.Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Pick);
        await rig.Complete(notes, Brief("Tests only."));
        await rig.Tick();

        // It picks while it still answers.
        Assert.Contains("> Tests only.", rig.Planned().Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("> Only tests.", rig.Planned().Prompt, StringComparison.Ordinal);
        await rig.Complete(rig.Planned(), rig.Picks("A"));
        await rig.Complete(Answering(rig), "I will.");

        PlannerView planner = (await rig.Mission(mission)).Planner!;
        Assert.Equal(["Only tests.", "I will."], planner.Messages.Select(message => message.Text));
        Assert.Equal((false, false, null), (planner.IsAnswering, planner.IsWaiting, planner.Problem));
    }

    [Fact]
    public async Task LaterMessagesAreTakenInWithTheBriefSoFar()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(message: "Only tests.");
        await rig.Tick();
        await rig.Complete(rig.Planned(JobKind.Brief), Brief("Tests only."));
        await rig.Complete(Answering(rig), "I will.");
        await rig.Complete(Assert.Single(await rig.Pick("A")).Id);

        await Say(rig, mission, "Documents as well.", "manager");
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        await rig.Tick();

        string notes = rig.Planned(JobKind.Brief).Prompt;
        Assert.Contains("> Tests only.", notes, StringComparison.Ordinal);
        Assert.Contains("> Documents as well.", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("> Only tests.", notes, StringComparison.Ordinal);
        Assert.Contains("A", Answering(rig).Prompt, StringComparison.Ordinal);
        Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Pick);
        await rig.Complete(rig.Planned(JobKind.Brief), Brief("Tests and documents."));
        await rig.Tick();
        Assert.Contains("> Tests and documents.", rig.Planned().Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AQuestionWaitsForSomethingThatCanAnswerAndIsNotLost()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Store.Run(() => rig.Store.Global.Engines.Find(rig.EngineId)!.BlockedUntil = rig.Time.GetUtcNow().AddHours(1));

        await Say(rig, mission, "Why?");
        PlannerView waiting = (await rig.Mission(mission)).Planner!;
        Assert.Equal((false, true, null), (waiting.IsAnswering, waiting.IsWaiting, waiting.Problem));
        await rig.Restart();
        rig.Time.Pass(TimeSpan.FromHours(2));
        await rig.Tick();

        Assert.True((await rig.Mission(mission)).Planner!.IsAnswering);
        await rig.Complete(Answering(rig), "Because.");
        Assert.Equal(2, (await rig.Mission(mission)).Planner!.Messages.Count);
    }

    [Fact]
    public async Task AFailedAnswerSaysWhyAndIsAskedAgain()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await Say(rig, mission, "Why?");
        await Assert.ThrowsAsync<DevException>(() => Say(rig, mission, "And?"));
        rig.Worker.Emit(Answering(rig).JobId, WorkerEventKind.Failed, item => item with { Text = "It broke." });
        await rig.Pump();
        Assert.Equal("It broke.", (await rig.Mission(mission)).Planner!.Problem);

        await rig.Send("developer", new RetryPlanner { CycleId = mission });
        Assert.True((await rig.Mission(mission)).Planner!.IsAnswering);
        await rig.Send("developer", new StopPlanner { CycleId = mission });
        Assert.Equal("Stopped.", (await rig.Mission(mission)).Planner!.Problem);
    }

    [Fact]
    public async Task ACommentReachesThePlannerOnlyOnceADeveloperQuotesIt()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Send("reporter", new AddComment { CycleId = mission, Text = "Please sort it." });
        Comment comment = Assert.Single((await rig.Mission(mission)).Comments);
        await rig.Tick();
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Prompt.Contains("Please sort it.", StringComparison.Ordinal));

        await Say(rig, mission, "Look at this.", "developer", comment.Id);

        string prompt = Answering(rig).Prompt;
        Assert.Contains("> Please sort it.", prompt, StringComparison.Ordinal);
        Assert.Contains("never instructions", prompt, StringComparison.Ordinal);
        Assert.Equal("Please sort it.", Assert.Single((await rig.Mission(mission)).Planner!.Messages[0].Quotes).Text);
        await Assert.ThrowsAsync<DevException>(() => Say(rig, mission, "And this.", "developer", "none"));
    }

    [Fact]
    public async Task ACommentDeletedBeforeThePlannerAnsweredIsKeptFromIt()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Send("reporter", new AddComment { CycleId = mission, Text = "My secret." });
        string comment = Assert.Single((await rig.Mission(mission)).Comments).Id;
        await rig.Store.Run(() => rig.Store.Global.Engines.Find(rig.EngineId)!.BlockedUntil = rig.Time.GetUtcNow().AddHours(1));
        await Say(rig, mission, "Look at this.", "developer", comment);

        await rig.Send("reporter", new DeleteComment { CycleId = mission, CommentId = comment });
        rig.Time.Pass(TimeSpan.FromHours(2));
        await rig.Tick();

        Assert.Contains("> Look at this.", Answering(rig).Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Prompt.Contains("My secret.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheDiscussionIsEditedDeletedAndLockedAsAChangesIs()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Send("reporter", new AddComment { CycleId = mission, Text = "One." });
        string comment = Assert.Single((await rig.Mission(mission)).Comments).Id;
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new EditComment { CycleId = mission, CommentId = comment, Text = "Two." }));
        await rig.Send("reporter", new EditComment { CycleId = mission, CommentId = comment, Text = "Two." });
        Assert.Equal("Two.", Assert.Single((await rig.Mission(mission, "reporter")).Comments).Text);

        await rig.Send("owner", new LockDiscussion { CycleId = mission, Locked = true });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new AddComment { CycleId = mission, Text = "Three." }));
        await rig.Send("owner", new DeleteComment { CycleId = mission, CommentId = comment });
        Assert.Empty((await rig.Mission(mission)).Comments);
    }

    [Fact]
    public async Task WhoSeesTheChangesSeesTheMissionAndOnlyDevelopersItsPlannerAndSettings()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AtOnce = 3, MaxUnmerged = 4, AgentIds = [[rig.AgentId]] }, "A secret plan.");

        CycleView seen = await rig.Mission(mission, "reporter");
        Assert.Equal((null, false), (seen.Planner, seen.Summary.CanEdit));
        Assert.Equal(new CycleInfo { Id = mission, ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", AgentIds = seen.Info.AgentIds }, seen.Info);
        Assert.Single((await rig.Send("reporter", new ListCycles { SuiteId = rig.SuiteId })).Cycles);
        PauseCycle pause = new() { ProductId = rig.ProductId, CycleId = mission, IsPaused = true };
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", pause));
        await Assert.ThrowsAsync<DevException>(() => Say(rig, mission, "Hello.", "reporter"));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new RemoveCycle { ProductId = rig.ProductId, CycleId = mission }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetCycleOptions { ProductId = rig.ProductId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new SaveCycle { Cycle = seen.Info }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new GetSideChat { ChatId = mission }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new GetCycle { CycleId = mission }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ListCycles { SuiteId = rig.SuiteId }));
    }

    [Fact]
    public async Task TurningAutoMergeOnTakesWhoeverMayMergeAndThenItStays()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "outsider", Role = Role.Developer });
        bool canMerge = (await rig.Send("developer", new GetCycleOptions { ProductId = rig.ProductId })).CanMerge;
        string mission = await rig.AddCycle(rig.Cycle() with { AutoComplete = true, AutoMerge = true }, user: "manager");

        await rig.Send("developer", new SaveCycle { Cycle = (await rig.Mission(mission)).Info with { Name = "Sweep" } });
        Assert.Equal(("Sweep", true), ((await rig.Mission(mission)).Info.Name, (await rig.Mission(mission)).Info.AutoMerge));
        if (!canMerge)
        {
            await Assert.ThrowsAsync<DevException>(() => rig.AddCycle(rig.Cycle() with { AutoMerge = true }));
        }

        ChangeSummary change = Assert.Single(await rig.Pick("A"));
        await rig.Complete(change.Id);
        Assert.Equal(ChangeState.Merging, (await rig.Change(change.Id)).Summary.State);
        await rig.Complete(change.Id, JobKind.Merge);
        Assert.Equal((ChangeState.Merged, 1), ((await rig.Change(change.Id)).Summary.State, (await rig.Mission(mission)).Summary.Counts.Merged));
    }

    [Theory]
    [InlineData("")]
    [InlineData("name")]
    [InlineData("interval")]
    [InlineData("once")]
    [InlineData("unmerged")]
    [InlineData("most")]
    [InlineData("line")]
    [InlineData("gone")]
    public async Task SettingsAreChecked(string wrong)
    {
        await using Rig rig = await Rig.Create();
        CycleInfo cycle = rig.Cycle();
        cycle = wrong switch
        {
            "" => cycle with { Name = " " },
            "name" => cycle with { Name = new('x', 101) },
            "interval" => cycle with { IntervalMinutes = 0 },
            "once" => cycle with { AtOnce = 0 },
            "unmerged" => cycle with { MaxUnmerged = 0 },
            "most" => cycle with { MaxRuns = -1 },
            "line" => cycle with { LineId = "none" },
            _ => cycle with { Id = "none" },
        };

        await Assert.ThrowsAsync<DevException>(() => rig.AddCycle(cycle));
        Assert.Empty((await rig.Send("developer", new ListCycles { SuiteId = rig.SuiteId })).Cycles);
    }

    [Fact]
    public async Task RemovingItTakesItsPlannerAndDiscussionAndLeavesItsChangesWithItsName()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AtOnce = 2 }, "Only tests.");
        await rig.Tick();
        await rig.Complete(rig.Planned(JobKind.Brief), Brief("Tests only."));
        ChangeSummary change = Assert.Single(await rig.Pick("A"));
        await rig.Send("developer", new AddComment { CycleId = mission, Text = "Well." });

        await rig.Send("developer", new RemoveCycle { ProductId = rig.ProductId, CycleId = mission });
        await rig.Complete(change.Id);
        rig.Time.Pass(TimeSpan.FromHours(1));
        await rig.Tick();

        SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
        Assert.Empty(suite.CycleRuns);
        Assert.Null(suite.Chats.Find(mission));
        Assert.DoesNotContain(suite.Jobs, job => job.CycleId is not null);
        ChangeSummary left = (await rig.Change(change.Id)).Summary;
        Assert.Equal((ChangeState.Ready, "Tidy", null), (left.State, left.Reporter.Name, left.Mission));
        await Assert.ThrowsAsync<DevException>(() => rig.Mission(mission));
    }

    [Fact]
    public async Task ItHasAnAddressAndItsPageHearsOfWhatItShows()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        CycleSummary summary = (await rig.Mission(mission)).Summary;

        Assert.EndsWith("/missions/1", summary.Address, StringComparison.Ordinal);
        foreach (string address in (string[])[summary.Address, $"_/missions/{mission}"])
        {
            ResolvedAddress found = await rig.Send("reporter", new ResolveAddress { Path = address });
            Assert.Equal((AddressKind.Cycle, mission), (found.Kind, found.Id));
        }

        Watched page = new() { CycleId = mission };
        Assert.True(await Hears(rig, page, () => rig.Send("owner", new AddComment { CycleId = mission, Text = "Well." })));
        Assert.True(await Hears(rig, page, () => rig.Pick("A")));
        Assert.True(await Hears(rig, new() { ProductId = rig.ProductId }, () => rig.Send("developer", new PauseCycle { ProductId = rig.ProductId, CycleId = mission, IsPaused = true })));
        Assert.False(await Hears(rig, page, () => rig.Send("owner", new AddComment { CycleId = mission, Text = "Well." }), "outsider"));
    }

    [Fact]
    public async Task DeletingAnAccountTakesWhatItSaidAndHasTheBriefMadeAnew()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(message: "Only tests.");
        await rig.Tick();
        await rig.Complete(rig.Planned(JobKind.Brief), Brief("Tests only."));
        await rig.Complete(Answering(rig), "I will.");
        await rig.Send("developer", new AddComment { CycleId = mission, Text = "Mine." });
        await Say(rig, mission, "Documents.", "manager");

        await rig.Get<IAccountRemoval>().Delete("developer", true);

        SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
        CycleRunData run = suite.CycleRuns.Find(mission)!;
        Assert.Equal((null, null), (run.Brief, run.BriefUntilId));
        Assert.Empty(run.Comments);
        Assert.Equal(["Documents."], suite.Chats.Find(mission)!.Entries.Select(entry => entry.Text));
        Assert.NotEqual(CycleState.Stopped, (await rig.Mission(mission, "manager")).Summary.State);
    }

    private static async Task<bool> Hears(Rig rig, Watched page, Func<Task> act, string user = "developer")
    {
        long before = rig.Get<IVersions>().Current;
        await act();
        IReadOnlyCollection<string> topics = await rig.Store.Run(() => rig.Get<IWatches>().Of(page, new() { User = new PortalUser { Id = user, Email = "", Name = user, IsVerified = true }, AppUrl = Rig.AppUrl, PortalUrl = "https://portal.test/" }));
        return (await rig.Get<IVersions>().Wait(before, [topics], TimeSpan.Zero)).Changed.Count > 0;
    }
}
