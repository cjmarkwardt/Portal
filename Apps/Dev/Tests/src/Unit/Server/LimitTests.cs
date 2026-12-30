namespace Markwardt.Portal.Dev.Tests;

/// <summary>Limits on all use of a subscription, and secondary ones on a part of it such as one model.</summary>
public sealed class LimitTests
{
    private readonly UsageWindow week = new() { Name = "Week", Percent = 10, Length = TimeSpan.FromDays(7) };

    private static UsageWindow Secondary(string scope, double percent, DateTimeOffset? resets = null)
        => new() { Name = $"Week ({scope})", Percent = percent, Scope = scope, Length = TimeSpan.FromDays(7), Resets = resets };

    private static async Task Read(Rig rig, params UsageWindow[] windows)
    {
        rig.Runner.Answers[RunnerQueryKind.Usage] = query => new() { QueryId = query.Id, Usage = windows };
        await rig.Send("owner", new ReadEngineUsage { EngineId = rig.EngineId });
    }

    private static async Task<EngineInfo> Engine(Rig rig)
        => (await rig.Send("owner", new GetRunners())).Runners.Single(runner => runner.Id == rig.Runner.Id).Engines.Single(engine => engine.Engine.Name == "Claude").Engine;

    private static async Task<AgentPick> Opus(Rig rig)
    {
        AgentLevel level = rig.Level([[rig.EngineId]]);
        return await rig.AddAgent("Opus", "owner", [level with { Groups = [[level.Groups[0][0] with { Model = "opus" }]] }]);
    }

    private static async Task<string> Given(Rig rig, AgentPick? agent = null)
    {
        string change = await rig.Report();
        if (agent is not null)
        {
            await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent });
        }

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        return change;
    }

    private static IEnumerable<string> Names(ChangeView view)
        => view.Agent!.Usage.Groups[0].Engines[0].Windows.Select(window => window.Name);

    [Fact]
    public async Task ASecondaryLimitHoldsOnlyWorkWithItsModelAndIsShownOnlyWithIt()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveEngine { RunnerId = rig.Runner.Id, Engine = (await Engine(rig)) with { LimitPercent = 90 } });
        await Read(rig, week, Secondary("Sonnet", 95));
        AgentPick other = await Opus(rig);

        ChangeView waiting = await rig.Change(await Given(rig));
        ChangeView working = await rig.Change(await Given(rig, other));

        Assert.Equal((ChangeState.Paused, "Waiting: at the usage limit."), (waiting.Summary.State, waiting.Pause!.Reason));
        Assert.Equal((true, "Sonnet"), (waiting.Agent!.Usage.IsAtLimit, waiting.Agent.Usage.LimitedBy));
        Assert.Equal(["Week", "Week (Sonnet)"], Names(waiting));
        Assert.Equal(ChangeState.Working, working.Summary.State);
        Assert.Equal(["Week"], Names(working));
        Assert.Equal((false, (string?)null), (working.Agent!.Usage.IsAtLimit, working.Agent.Usage.LimitedBy));
        Assert.Equal(2, (await Engine(rig)).Usage.Count);
    }

    [Fact]
    public async Task APrimaryLimitHoldsEveryModelAndNamesNoSecondaryOne()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveEngine { RunnerId = rig.Runner.Id, Engine = (await Engine(rig)) with { LimitPercent = 90 } });
        await Read(rig, week with { Percent = 95 }, Secondary("Sonnet", 95));

        ChangeView waiting = await rig.Change(await Given(rig, await Opus(rig)));

        Assert.Equal((ChangeState.Paused, true, (string?)null), (waiting.Summary.State, waiting.Agent!.Usage.IsAtLimit, waiting.Agent.Usage.LimitedBy));
    }

    [Fact]
    public async Task WorkRefusedAtASecondaryLimitBlocksItsModelAlone()
    {
        await using Rig rig = await Rig.Create();
        AgentPick other = await Opus(rig);
        string change = await Given(rig);
        DateTimeOffset resets = rig.Time.GetUtcNow().AddDays(2);

        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.LimitReached, item => item with { ResetsAt = resets, Windows = [week, Secondary("Sonnet", 100, resets)] });
        await rig.Pump();

        EngineData engine = rig.Store.Global.Engines.Find(rig.EngineId)!;
        Assert.Null(engine.BlockedUntil);
        Assert.Equal(new ModelBlock { Scope = "Sonnet", Until = resets }, Assert.Single(engine.BlockedModels));
        Assert.Equal(ChangeState.Paused, (await rig.Change(change)).Summary.State);
        Assert.Equal("Sonnet", (await rig.Change(change)).Agent!.Usage.LimitedBy);
        Assert.Equal(ChangeState.Working, (await rig.Change(await Given(rig, other))).Summary.State);
    }

    [Fact]
    public async Task WorkRefusedWithAPrimaryLimitFullBlocksTheEngineUntilThatResets()
    {
        await using Rig rig = await Rig.Create();
        string change = await Given(rig);
        DateTimeOffset soon = rig.Time.GetUtcNow().AddHours(3);
        DateTimeOffset later = rig.Time.GetUtcNow().AddDays(2);

        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.LimitReached, item => item with { ResetsAt = later, Windows = [week with { Percent = 100, Resets = soon }, Secondary("Sonnet", 100, later)] });
        await rig.Pump();

        EngineData engine = rig.Store.Global.Engines.Find(rig.EngineId)!;
        Assert.Equal(soon, engine.BlockedUntil);
        Assert.Empty(engine.BlockedModels);
    }

    [Fact]
    public async Task WhatWorkReportsKeepsTheLimitsItDoesNotHearOfAndAReadingReplacesThemAll()
    {
        await using Rig rig = await Rig.Create();
        await Read(rig, week, Secondary("Sonnet", 30));
        string change = await Given(rig);

        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Completed, item => item with { Windows = [week with { Percent = 20 }, new() { Name = "Session", Percent = 5 }] });
        await rig.Pump();
        IReadOnlyList<UsageWindow> merged = (await Engine(rig)).Usage;
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await Read(rig, week);

        Assert.Equal([("Week", 20d), ("Week (Sonnet)", 30), ("Session", 5)], merged.Select(window => (window.Name, window.Percent)));
        Assert.Equal(["Week"], (await Engine(rig)).Usage.Select(window => window.Name));
    }

    [Theory]
    [InlineData("Fable", "fable", true)]
    [InlineData("Fable", "fable 5.1", true)]
    [InlineData("Fable", "sonnet", false)]
    [InlineData("Fable", null, false)]
    [InlineData("Opus", "opus[1m]", true)]
    [InlineData("GPT-5.3-Codex-Spark", "gpt-5.3-codex-spark", true)]
    [InlineData("GPT-5.3-Codex-Spark", "codex", false)]
    [InlineData("GPT-5.6-Luna", "luna", true)]
    [InlineData("GPT-5.4-Luna", "luna", false)]
    [InlineData("GPT-5.4-Luna", "luna 5.4", true)]
    [InlineData("Cowork", "sonnet", false)]
    public void ASecondaryLimitIsOfTheModelItNames(string scope, string? model, bool covers)
    {
        EngineData engine = new() { Id = "e", Offered = [.. new[] { "codex", "codex 5.3", "luna", "luna 5.6", "luna 5.4" }.Select(name => new ModelOption { Name = name })] };

        Assert.Equal(covers, new EngineLimits(TimeProvider.System).Covers(engine, Secondary(scope, 1), model));
    }
}
