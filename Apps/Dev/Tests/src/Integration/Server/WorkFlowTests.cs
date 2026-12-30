namespace Markwardt.Portal.Dev.Tests;

/// <summary>The AI's work on changes, against a real worker.</summary>
public sealed class WorkFlowTests
{
    [Fact]
    public async Task SoftAndHardPausesKeepTheWorkAndAQueuedPromptFollowsADrop()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "write a.txt 1\nstatus started\nsleep 2\nwrite b.txt 2\nwrite c.txt 3" });
        await live.Status(change, "started");
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });
        ChangeView paused = await live.Until(change, ChangeState.Paused);
        Assert.True(paused.CheckpointBehind);
        await rig.Send("developer", new ResumeWork { ChangeId = change });
        await live.Until(change, ChangeState.Ready);
        Assert.Equal("3", await live.Read("c.txt", change));

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "status again\nsleep 30\nwrite never.txt x" });
        await live.Status(change, "again");
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "write joined.txt yes" });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "write queued.txt yes", Queue = true });
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Hard });
        await live.Until(change, ChangeState.Paused);
        await rig.Send("developer", new DropWork { ChangeId = change });
        await live.Until(change, ChangeState.Ready);

        Assert.Equal("yes", await live.Read("queued.txt", change));
        Assert.Null(await live.Read("never.txt", change));
    }

    [Fact]
    public async Task AFailureBeforeTheAiHasThePromptKeepsThePrompt()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await rig.Report();
        string repository = Path.Combine(live.SuiteData, "repos", rig.ProductId + ".git");
        Directory.Move(repository, repository + ".away");

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "write kept.txt yes" });
        ChangeView failed = await live.Until(change, ChangeState.Paused);
        Assert.True(failed.Pause!.IsFailure);
        Directory.Move(repository + ".away", repository);
        await rig.Send("developer", new ResumeWork { ChangeId = change });
        ChangeView ready = await live.Until(change, ChangeState.Ready);

        Assert.Equal("yes", await live.Read("kept.txt", change));
        Assert.Single(ready.Thread, entry => entry.Kind == ThreadEntryKind.Prompt);
    }

    [Fact]
    public async Task SwitchingTheLevelWhileWorkingRestartsTheWorkWhichGoesOn()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await rig.Report();

        AgentPick agent = await rig.AddAgent("Two", "owner", [rig.Level([[live.EngineId]]), rig.Level([[live.EngineId]], "Deep", "high")]);
        string deep = (await rig.Send("owner", new GetAgents())).Agents.Single(item => item.Agent.Id == agent.AgentId).Agent.Levels.Single(level => level.Name == "Deep").Id;
        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent });

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "status started\nsleep 2\nwrite a.txt 1" });
        await live.Status(change, "started");
        ChangeView before = await rig.Change(change);
        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent with { LevelId = deep } });
        ChangeView after = await live.Until(change, ChangeState.Ready);

        Assert.Equal(("Standard", "Deep"), (before.Agent!.LevelName, after.Agent!.LevelName));
        Assert.Equal("1", await live.Read("a.txt", change));
    }

    [Fact]
    public async Task AFailedRunsCheckpointIsUpdatedByHand()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "write a.txt 1\nfail It broke." });
        ChangeView failed = await live.Until(change, ChangeState.Paused);
        Assert.Contains("It broke.", failed.Pause!.Reason, StringComparison.Ordinal);
        Assert.True(failed.CheckpointBehind);
        await rig.Send("developer", new UpdateCheckpoint { ChangeId = change });
        await rig.Send("developer", new DropWork { ChangeId = change });
        ChangeView ready = await rig.Change(change);

        Assert.False(ready.CheckpointBehind);
        Assert.Contains((await rig.Send("developer", new GetChangedFiles { ChangeId = change })).Files, file => file.Path == "a.txt");
        await live.Merge(change);
        Assert.Equal("1", await live.Read("a.txt"));
    }

    [Fact]
    public async Task AChangeGivenToAnotherAgentGoesOnWithItFromDevsRecord()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        AgentPick other = await rig.AddAgent("Other", "owner", [[await live.AddEngine("Other")]]);
        string change = await rig.Report();
        await live.Work(change, "write a.txt 1");

        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = other });
        ChangeView moved = await live.Work(change, "write b.txt 2");

        Assert.Equal("1", await live.Read("a.txt", change));
        Assert.Equal("2", await live.Read("b.txt", change));
        Assert.Equal("Other", moved.Agent!.AgentName);
    }

    [Fact]
    public async Task LoopsRunTheirCountAndCyclesMergeChangeAfterChange()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await rig.Report();

        await rig.Send("developer", new StartLoop { ChangeId = change, Text = "append log.txt x", MaxRuns = 3 });
        await live.Until(async () => await rig.Change(change) is { Loop: null, Summary.State: ChangeState.Ready }, "the loop");
        Assert.Equal("xxx", await live.Read("log.txt", change));

        await rig.Send("developer", new SaveCycle
        {
            Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "append cycle.txt y", IntervalMinutes = 1, MaxRuns = 2, AutoMerge = true },
        });
        for (int run = 1; run <= 2; run++)
        {
            await rig.Tick();
            await live.Until(async () => (await rig.Send("developer", new ListChanges { SuiteId = rig.SuiteId, State = ChangeState.Merged })).Changes.Count == run, "the cycle");
            rig.Time.Pass(TimeSpan.FromMinutes(2));
        }

        Assert.Equal("yy", await live.Read("cycle.txt"));
    }

    [Fact]
    public async Task CancellingReopeningAndDeletingAChange()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        string change = await rig.Report();
        await live.Work(change, "write a.txt 1");

        await rig.Send("developer", new CancelChange { ChangeId = change, Reason = " Not wanted. " });
        ChangeView cancelled = await rig.Change(change);
        Assert.Equal(ChangeState.Cancelled, cancelled.Summary.State);
        Assert.Equal("Not wanted.", cancelled.CancelReason);
        await rig.Send("developer", new ReopenChange { ChangeId = change });
        Assert.Equal(ChangeState.Ready, (await rig.Change(change)).Summary.State);
        await rig.Send("developer", new DeleteChange { ChangeId = change });

        string copy = Path.Combine(live.SuiteData, "copies", change);
        await live.Until(() => Task.FromResult(!Directory.Exists(copy)), "the copy to go");
        Assert.False(Directory.Exists(Path.Combine(live.SuiteData, "gits", change)));
        await Assert.ThrowsAsync<DevException>(() => rig.Change(change));
    }

    [Fact]
    public async Task AChangeIsReplicatedWithItsFilesAndConversation()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        await live.Merged("write base.txt one");
        string next = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;
        Assert.Equal("one", await live.Read("base.txt", line: next));
        string original = await rig.Report();
        await live.Work(original, "write fix.txt fixed");

        string copy = (await rig.Send("developer", new Replicate { ChangeId = original, LineId = next })).Id;
        string history = await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(copy)!.History!);
        await live.Work(copy, "write fix.txt fixed");
        await live.Merge(copy);

        Assert.Contains("+fixed", history, StringComparison.Ordinal);
        Assert.Contains("Asked: write fix.txt fixed", history, StringComparison.Ordinal);
        Assert.Equal("fixed", await live.Read("fix.txt", line: next));
        Assert.Null(await live.Read("fix.txt"));
        ChangeView replica = await rig.Send("developer", new GetChange { ChangeId = copy });
        Assert.Contains(replica.Related, other => other.ChangeId == original && other.IsOriginal);
        ChangeView source = await rig.Send("developer", new GetChange { ChangeId = original });
        Assert.Contains(source.Related, other => other.ChangeId == copy && !other.IsOriginal);
    }

    [Fact]
    public async Task AUsageLimitPausesTheWorkWhichResumesByItself()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        RunnerEngine engine = (await rig.Send("owner", new GetRunners())).Runners.SelectMany(runner => runner.Engines).Single(item => item.Engine.Id == live.EngineId);
        await rig.Send("owner", new SaveEngine { RunnerId = (await rig.Store.Run(() => rig.Store.Global.Engines.Find(live.EngineId)!.ComputerId))!, Engine = engine.Engine with { LimitTokens = 50 } });
        string change = await rig.Report();

        // A runner says what was used when its work ends, so the next prompt is the one that waits.
        await live.Work(change, "tokens 100\nwrite a.txt 1");
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "write c.txt 3" });
        ChangeView paused = await live.Until(change, ChangeState.Paused);
        Assert.True(paused.Pause!.AutoResumes);
        rig.Time.Pass(TimeSpan.FromHours(25));
        await rig.Tick();
        await live.Until(change, ChangeState.Ready);
        Assert.Equal("3", await live.Read("c.txt", change));

        // The stand-in names the reset by the real clock, so it is put past the test's.
        double seconds = Math.Max(0, (rig.Time.GetUtcNow() - DateTimeOffset.UtcNow).TotalSeconds) + 3600;
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = FormattableString.Invariant($"limit {seconds:F0}\nwrite b.txt 2") });
        await live.Until(change, ChangeState.Paused);
        TimeSpan behind = DateTimeOffset.UtcNow - rig.Time.GetUtcNow();
        rig.Time.Pass((behind > TimeSpan.Zero ? behind : TimeSpan.Zero) + TimeSpan.FromHours(2));
        await rig.Tick();
        await live.Until(change, ChangeState.Ready);
        Assert.Equal("2", await live.Read("b.txt", change));
    }

    [Fact]
    public async Task ASentPromptJoinsTheWorkAQueuedOneFollowsAndAPausedChangeChangesAgent()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        AgentPick other = await rig.AddAgent("Other", "owner", [[await live.AddEngine("Other")]]);
        string change = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "status started\nsleep 2\nappend order.txt a" });
        await live.Status(change, "started");
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "append order.txt c", Queue = true });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "append order.txt b" });
        await live.Until(change, ChangeState.Ready);
        Assert.Equal("abc", await live.Read("order.txt", change));

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "status again\nsleep 30" });
        await live.Status(change, "again");
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Hard });
        await live.Until(change, ChangeState.Paused);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "append order.txt d" });
        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = other });
        Assert.Equal(ChangeState.Paused, (await rig.Change(change)).Summary.State);
        await rig.Send("developer", new ResumeWork { ChangeId = change });
        await live.Until(change, ChangeState.Ready);

        Assert.Equal("abcd", await live.Read("order.txt", change));
    }
}
