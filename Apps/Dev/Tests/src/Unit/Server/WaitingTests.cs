namespace Markwardt.Portal.Dev.Tests;

/// <summary>What a suite says of its work: who did it, what waits and what is missing.</summary>
public sealed class WaitingTests
{
    [Fact]
    public async Task EachTurnAndMergeNamesItsAgentAndAMergeWhatItAltered()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ApplyMerge)] = _ => new MergeOutcome { Commit = "merged", HasChanges = true, Altered = [new() { Path = "a.cs", Status = "modified" }] };

        string change = await rig.Merged();

        ThreadEntry[] done = [.. (await rig.Change(change)).Thread.Where(entry => entry.Kind == ThreadEntryKind.Summary)];
        Assert.Equal(["Daily", "Daily"], done.Select(entry => entry.AgentName!.Split(' ')[0]));
        Assert.All(done, entry => Assert.Equal("owner", entry.EngineOwner!.Id));
        Assert.Empty(done[0].Alterations);
        Assert.Equal("a.cs", Assert.Single(done[1].Alterations).Path);
    }

    [Fact]
    public async Task HostsAreToldOnceThatWorkWaitsForAnAgent()
    {
        await using Rig rig = await Rig.Create();
        await rig.Store.Run(() => rig.Store.Global.Engines.Find(rig.EngineId)!.BlockedUntil = rig.Time.GetUtcNow().AddDays(1));
        async Task<int> Told() => (await rig.Send("owner", new GetNotifications())).Notifications.Count(notice => notice.Text.EndsWith("for the default agent", StringComparison.Ordinal));
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });

        await rig.Tick();
        await rig.Tick();

        Assert.Equal(1, await Told());
        Assert.DoesNotContain((await rig.Send("developer", new GetNotifications())).Notifications, notice => notice.Text.Contains("default agent", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASuiteListsWhatIsMissingForHostsAndOnlySaysSoToOthers()
    {
        await using Rig rig = await Rig.Create();
        Assert.Empty((await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId })).Setup);

        await rig.Send("owner", new RemoveAgent { SuiteId = rig.SuiteId, AgentId = rig.Agent.AgentId });

        IReadOnlyList<SetupItem> missing = (await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId })).Setup;
        Assert.Contains(missing, item => item.Text == "Add it to the suite and share it" && !item.IsDone);
        Assert.Contains(missing, item => item.Text == "Register a runner" && item.IsDone && item.Address == "agents?tab=computer");
        Assert.Contains(missing, item => item.Text == "Add an engine to it" && item.Address == "agents?tab=runners");
        SuiteView developer = await rig.Send("developer", new GetSuite { SuiteId = rig.SuiteId });
        Assert.Equal((true, 0), (developer.HasNoAgent, developer.Setup.Count));
    }
}
