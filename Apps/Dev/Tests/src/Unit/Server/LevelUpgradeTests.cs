namespace Markwardt.Portal.Dev.Tests;

/// <summary>Agents saved with levels, and what named them, loaded by the module whose agents have none.</summary>
public sealed class LevelUpgradeTests
{
    private static LevelPick Pick(string agent, string level)
        => new() { AgentId = agent, LevelId = level };

    private static LevelTarget Of(string agent, string level)
        => new() { AgentId = agent, LevelId = level };

    private static LevelData Level(string id, string name, params LevelTarget[] targets)
        => new() { Id = id, Name = name, Groups = [.. targets.Select(target => (IReadOnlyList<LevelTarget>)[target])] };

    // Gives an agent the form it was saved in.
    private static void Age(AgentData agent, string usual, params LevelData[] levels)
    {
        agent.Groups = [];
        agent.Origin = null;
        agent.Levels = [.. levels];
        agent.DefaultLevelId = usual;
    }

    private static SuiteState Suite(Rig rig)
        => rig.Store.Suite(rig.SuiteId)!;

    private static AgentData Named(Rig rig, string name)
        => rig.Store.Global.Agents.Peek().Concat(Suite(rig).Data.Agents).Single(agent => agent.Name == name);

    private static string Written(Rig rig)
        => string.Join('\n', rig.Store.Global.Agents.Peek().Select(agent => JsonSerializer.Serialize(agent, DevJson.Options)).Order(StringComparer.Ordinal)
            .Append(JsonSerializer.Serialize(Suite(rig).Data, DevJson.Options))
            .Concat(Suite(rig).Changes.Peek().Select(change => JsonSerializer.Serialize(change, DevJson.Options))));

    private static async Task<string> Chat(Rig rig, string change)
    {
        string chat = (await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "Why?" })).Id;
        await rig.Complete(change, JobKind.Chat);
        return chat;
    }

    // A suite as the version with levels left it: Daily with three levels, its middle one the default.
    private static async Task<World> Old(bool isRestarted = true)
    {
        Rig rig = await Rig.Create();
        string second = await rig.AddEngine("Second");
        string backed = await rig.AddAgent("Backed", "owner", [[second]]);
        string ours = (await rig.Send("owner", new SaveAgent { SuiteId = rig.SuiteId, Agent = new() { Id = "", Name = "Ours", Groups = [[new() { AgentId = rig.AgentId }]] } })).Id;
        string change = await rig.Report();
        string plain = await rig.Report();
        await rig.Complete(change, JobKind.Title);
        await rig.Complete(plain, JobKind.Title);
        string chat = await Chat(rig, change);
        string cycle = (await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", IntervalMinutes = 6000 } })).Id;
        string daily = rig.AgentId;
        await rig.Store.Run(() =>
        {
            LevelTarget Engine(string engine, string model, string? effort) => new() { EngineId = engine, Model = model, Effort = effort };
            Age(rig.Store.Global.Agents.Find(daily)!, "standard",
                Level("quick", "Quick", Engine(rig.EngineId, "haiku", "low")),
                Level("standard", "Standard", Engine(rig.EngineId, "sonnet", "medium"), Of(backed, "only")),
                Level("deep", "Deep", Engine(rig.EngineId, "opus", "high"), Of(daily, "quick"), Of(daily, "gone")) with { ImageEngineId = "images", ImageModel = "m", ImageQuality = "High", MaxSessions = 2 });
            Age(rig.Store.Global.Agents.Find(backed)!, "only", Level("only", "Only", Engine(second, "sonnet", "low")));
            SuiteState suite = Suite(rig);
            Age(suite.Data.Agents.Single(agent => agent.Id == ours), "a", Level("a", "Standard", Of(daily, "deep")), Level("b", "Cheap", Of(daily, "quick"), Of(daily, "standard")));
            suite.Data.AgentsVersion = 1;
            suite.Data.Defaults = new();
            suite.Data.Turns = new() { [$"{daily}/deep/1"] = 3, [$"{daily}/standard/0"] = 1, ["Merge/0"] = 2, ["cycle/x/0"] = 4, [$"{daily}/gone/0"] = 5 };
            suite.Changes.Find(change)!.Agent = Pick(daily, "deep");
            suite.Chats.Find(chat)!.Agent = Pick(daily, "quick");
            suite.Chats.Find(chat)!.AgentId = null;
            suite.Products.Find(rig.ProductId)!.Cycles.Single().Picks = [[Pick(daily, "deep"), Pick(ours, "b")], [Pick(backed, "only")]];
            suite.Data.DefaultAgent = Pick(daily, "quick");
            suite.Data.JobPicks = new() { [SuiteJobKind.Merge] = [[Pick(daily, "deep"), Pick(daily, "gone")], [Pick("gone", "gone")]], [SuiteJobKind.Help] = [[Pick(ours, "b")]], [SuiteJobKind.Release] = [[Pick("gone", "gone")]] };
            suite.Products.Find(rig.ProductId)!.DefaultAgent = Pick(ours, "a");
        });
        if (isRestarted)
        {
            await rig.Restart();
        }

        return new(rig, daily, backed, ours, change, plain, chat, cycle);
    }

    [Fact]
    public async Task EachLevelBecomesAnAgentAndTheDefaultOneStaysTheAgent()
    {
        World old = await Old();
        await using Rig rig = old.Rig;

        await rig.Store.Run(() =>
        {
            Assert.Equal(["Backed", "Daily", "Daily Deep", "Daily Quick"], rig.Store.Global.Agents.Peek().Select(agent => agent.Name).Order());
            Assert.Equal(["Ours", "Ours Cheap"], Suite(rig).Data.Agents.Select(agent => agent.Name));
            (AgentData daily, AgentData deep, AgentData quick) = (Named(rig, "Daily"), Named(rig, "Daily Deep"), Named(rig, "Daily Quick"));
            Assert.Equal((old.Daily, "owner", "owner"), (daily.Id, deep.OwnerId, quick.OwnerId));
            Assert.Equal([[new() { EngineId = rig.EngineId, Model = "sonnet", Effort = "medium" }], [new() { AgentId = old.Backed }]], daily.Groups);
            Assert.Equal([[new() { EngineId = rig.EngineId, Model = "opus", Effort = "high" }], [new() { AgentId = quick.Id }]], deep.Groups);
            Assert.Equal(("images", "High", (int?)2), (deep.ImageEngineId, deep.ImageQuality, deep.MaxSessions));
            Assert.Equal([[new() { AgentId = deep.Id }]], Named(rig, "Ours").Groups);
            Assert.Equal([[new() { AgentId = quick.Id }], [new() { AgentId = daily.Id }]], Named(rig, "Ours Cheap").Groups);
            Assert.All(rig.Store.Global.Agents.Peek().Concat(Suite(rig).Data.Agents), agent => Assert.Empty(agent.Levels));
        });
    }

    [Fact]
    public async Task WhatNamedALevelFollowsIt()
    {
        World old = await Old();
        await using Rig rig = old.Rig;

        await rig.Store.Run(() =>
        {
            SuiteState suite = Suite(rig);
            (string deep, string quick, string cheap) = (Named(rig, "Daily Deep").Id, Named(rig, "Daily Quick").Id, Named(rig, "Ours Cheap").Id);
            Assert.Equal((deep, null, quick), (suite.Changes.Find(old.Change)!.AgentId, suite.Changes.Find(old.Plain)!.AgentId, suite.Chats.Find(old.Chat)!.AgentId));
            Assert.Equal([[deep, cheap], [old.Backed]], suite.Products.Find(rig.ProductId)!.Cycles.Single().AgentIds);
            Assert.Equal([DefaultUse.NewChanges, DefaultUse.Merges, DefaultUse.Help], suite.Data.Defaults.Keys.Order());
            Assert.Equal([[quick]], suite.Data.Defaults[DefaultUse.NewChanges]);
            Assert.Equal([[deep]], suite.Data.Defaults[DefaultUse.Merges]);
            Assert.Equal([[cheap]], suite.Data.Defaults[DefaultUse.Help]);
            Assert.Equal([[old.Ours]], suite.Products.Find(rig.ProductId)!.Defaults[DefaultUse.NewChanges]);
            Assert.Equal(new[] { old.Backed, old.Daily, deep, quick }.Order(), suite.Data.Added.Where(added => added.Value.IsShared).Select(added => added.Key).Order());
            Assert.Equal(new Dictionary<string, int> { [$"{deep}/1"] = 3, [$"{old.Daily}/0"] = 1, ["Merges/0"] = 2, ["cycle/x/0"] = 4 }, suite.Data.Turns);
        });
        await rig.Send("developer", new SendPrompt { ChangeId = old.Change, Text = "Fix it." });
        await rig.Send("developer", new SendPrompt { ChangeId = old.Plain, Text = "Fix it." });

        Assert.Equal(("Daily Deep", "opus", "high"), ((await rig.Change(old.Change)).Agent!.Name, rig.Job(old.Change).Engine.Model, rig.Job(old.Change).Engine.Effort));
        Assert.Equal(("Ours", "opus"), ((await rig.Change(old.Plain)).Agent!.Name, rig.Job(old.Plain).Engine.Model));
    }

    [Fact]
    public async Task WorkUnderWayAndAQueuedPromptGoOnAndStillCount()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Then this.", Queue = true });
        string job = rig.Job(change).JobId;
        string session = "";
        await rig.Store.Run(() =>
        {
            Age(rig.Store.Global.Agents.Find(rig.AgentId)!, "standard",
                Level("standard", "Standard", new LevelTarget { EngineId = rig.EngineId, Model = "sonnet" }),
                Level("deep", "Deep", new LevelTarget { EngineId = rig.EngineId, Model = "opus" }) with { MaxSessions = 1 });
            SuiteState suite = Suite(rig);
            suite.Data.AgentsVersion = 1;
            suite.Data.DefaultAgent = Pick(rig.AgentId, "standard");
            suite.Data.Defaults = new();
            suite.Changes.Find(change)!.Agent = Pick(rig.AgentId, "deep");
            suite.Changes.Find(change)!.Sessions[rig.EngineId] = session = "conversation";
            JobData running = suite.Jobs.Find(job)!;
            (running.Agent, running.LevelIds, running.AgentId, running.AgentIds) = (Pick(rig.AgentId, "deep"), ["deep"], null, []);
        });

        await rig.Restart();
        string second = await rig.Report();
        string deep = await rig.Store.Run(() => Named(rig, "Daily Deep").Id);
        await rig.Send("developer", new SetAgent { ChangeId = second, AgentId = deep });
        await rig.Send("developer", new SendPrompt { ChangeId = second, Text = "Fix that." });
        ChangeView held = await rig.Change(second);
        await rig.Store.Run(() =>
        {
            JobData running = Suite(rig).Jobs.Find(job)!;
            Assert.Equal((deep, "Daily Deep"), (running.AgentId, running.AgentName));
            Assert.Equal([deep], running.AgentIds);
            Assert.Equal(session, Suite(rig).Changes.Find(change)!.Sessions[rig.EngineId]);
        });
        await rig.Complete(change);

        Assert.Contains("session limit", held.Pause!.Reason, StringComparison.Ordinal);
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
        Assert.Equal("opus", rig.Job(change).Engine.Model);
    }

    [Fact]
    public async Task NothingChangesAndNoWorkStartsUntilTheUpdateStays()
    {
        World old = await Old(false);
        await using Rig rig = old.Rig;
        await rig.Store.Run(() => Suite(rig).Products.Find(rig.ProductId)!.Cycles.Single().LastStart = null);
        string before = await rig.Store.Run(() => Written(rig));
        int jobs = rig.Runner.Jobs.Count;
        rig.IsSettled = false;

        await rig.Restart();
        string held = await rig.Store.Run(() => Written(rig));
        await rig.Get<IPortalModuleHooks>().Settled();
        rig.Time.Pass(TimeSpan.FromDays(10));
        await rig.Tick();
        string later = await rig.Store.Run(() => Written(rig));
        int started = rig.Runner.Jobs.Count - jobs;
        rig.IsSettled = true;
        await rig.Get<IPortalModuleHooks>().Settled();
        string deep = await rig.Store.Run(() => Suite(rig).Changes.Find(old.Change)!.AgentId!);
        await rig.Tick();

        Assert.Equal((before, before, 0), (held, later, started));
        Assert.Equal(await rig.Store.Run(() => Named(rig, "Daily Deep").Id), deep);
        Assert.True(rig.Runner.Jobs.Count > jobs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnePartSavedBeforeAnInterruptionFitsTheOtherCarriedOverLater(bool isSuiteSaved)
    {
        World old = await Old(false);
        await using Rig rig = old.Rig;
        string file = isSuiteSaved ? Path.Combine(rig.Folder, "data", "dev.db") : await rig.Store.Run(() => Suite(rig).File);
        string kept = Path.Combine(rig.Folder, "kept.db");
        await rig.App.DisposeAsync();
        await Copy(file, kept);
        await rig.Restart();
        string whole = await rig.Store.Run(() => Written(rig));

        await rig.App.DisposeAsync();
        await Copy(kept, file);
        await rig.Restart();
        string again = await rig.Store.Run(() => Written(rig));
        await rig.Restart();

        Assert.Equal(whole, again);
        Assert.Equal(whole, await rig.Store.Run(() => Written(rig)));
        Assert.Equal("Daily Deep", (await rig.Change(old.Change)).Agent!.Name);
    }

    [Fact]
    public async Task ASuiteRestoredFromAnOldBackupFollowsAgentsCarriedOverBefore()
    {
        World old = await Old(false);
        await using Rig rig = old.Rig;
        string backup = await rig.BackUp();
        await rig.Restart();
        (string deep, string quick) = await rig.Store.Run(() => (Named(rig, "Daily Deep").Id, Named(rig, "Daily Quick").Id));
        AgentInfo renamed = (await rig.Send("owner", new GetAgents())).Agents.Single(agent => agent.Agent.Id == deep).Agent with { Name = "Thinker", ImageEngineId = null, ImageQuality = null };
        await rig.Send("owner", new SaveAgent { Agent = renamed });
        await rig.Send("owner", new RemoveAgent { AgentId = quick });
        await rig.Send("owner", new SetAgent { ChangeId = old.Change, AgentId = old.Backed });

        await rig.Admin(new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup });

        Assert.Equal(("Thinker", deep), ((await rig.Change(old.Change)).Agent!.Name, (await rig.Change(old.Change)).Agent!.AgentId));
        await rig.Store.Run(() =>
        {
            SuiteState suite = Suite(rig);
            Assert.Equal(LevelUpgrade.Version, suite.Data.AgentsVersion);
            Assert.Equal(new[] { old.Backed, old.Daily, deep }.Order(), suite.Data.Added.Keys.Order());
            Assert.False(suite.Data.Defaults.ContainsKey(DefaultUse.NewChanges));
            Assert.Null(rig.Store.Global.Agents.Find(suite.Chats.Find(old.Chat)!.AgentId!));
            Assert.Equal(3, rig.Store.Global.Agents.Peek().Count());
        });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AskSideChat { ChangeId = old.Change, ChatId = old.Chat, Text = "And?" }));
    }

    [Fact]
    public async Task ChangesAndCyclesOfAgentsAndLevelsThatAreGoneSaySoAndDoNotTakeTheDefault()
    {
        World old = await Old(false);
        await using Rig rig = old.Rig;
        await rig.Store.Run(() =>
        {
            SuiteState suite = Suite(rig);
            suite.Changes.Find(old.Change)!.Agent = Pick(old.Daily, "gone");
            suite.Changes.Find(old.Plain)!.Agent = Pick("gone", "gone");
            suite.Products.Find(rig.ProductId)!.Cycles.Single().Picks = [[Pick("gone", "gone")]];
            suite.Data.DefaultAgent = Pick(old.Daily, "gone");
        });

        await rig.Restart();

        Assert.True((await rig.Change(old.Change)).Agent!.IsGone);
        Assert.True((await rig.Change(old.Plain)).Agent!.IsGone);
        await rig.Store.Run(() =>
        {
            Assert.Single(Assert.Single(Suite(rig).Products.Find(rig.ProductId)!.Cycles.Single().AgentIds));
            Assert.False(Suite(rig).Data.Defaults.ContainsKey(DefaultUse.NewChanges));
        });
        rig.Time.Pass(TimeSpan.FromDays(10));
        await rig.Tick();
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
    }

    [Fact]
    public async Task NamesThatAreTakenOrTooLongStayApart()
    {
        await using Rig rig = await Rig.Create();
        string longest = new('x', 40);
        string taken = await rig.AddAgent("Daily Deep", "owner", [[rig.EngineId]]);
        string wide = await rig.AddAgent(longest, "owner", [[rig.EngineId]]);
        LevelTarget target = new() { EngineId = rig.EngineId, Model = "sonnet" };
        await rig.Store.Run(() =>
        {
            Age(rig.Store.Global.Agents.Find(rig.AgentId)!, "gone", Level("one", "Standard", target), Level("two", "Deep", target), Level("three", "deep", target));
            Age(rig.Store.Global.Agents.Find(taken)!, "only", Level("only", "Only", target));
            Age(rig.Store.Global.Agents.Find(wide)!, "one", Level("one", "One", target), Level("two", longest, target), Level("three", longest, target));
            Suite(rig).Data.AgentsVersion = 1;
        });

        await rig.Restart();

        await rig.Store.Run(() =>
        {
            List<string> names = [.. rig.Store.Global.Agents.Peek().Select(agent => agent.Name)];
            Assert.Equal(7, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(["Daily", "Daily Deep", "Daily Deep 2", "Daily deep 3"], names.Where(name => name.StartsWith("Daily", StringComparison.Ordinal)).Order(StringComparer.OrdinalIgnoreCase));
            Assert.All(names, name => Assert.InRange(name.Length, 1, 80));
            Assert.Equal("Daily", rig.Store.Global.Agents.Find(rig.AgentId)!.Name);
            Assert.Equal("Daily Deep", rig.Store.Global.Agents.Find(taken)!.Name);
        });
    }

    [Fact]
    public void AnAgentIsReadAsThePreviousVersionWroteIt()
    {
        string json = """{"id":"a","ownerId":"u","name":"Daily","defaultLevelId":"l","levels":[{"id":"l","name":"Standard","groups":[[{"engineId":"e","model":"opus 5.6","effort":"high"},{"agentId":"b","levelId":"m"}]],"imageEngineId":"i","imageModel":null,"imageQuality":"High","maxSessions":3}]}""";
        GlobalState global = new();
        global.Agents.Add(JsonSerializer.Deserialize<AgentData>(json, DevJson.Options)!);
        global.Agents.Add(new() { Id = "b", OwnerId = "u", Name = "Other", DefaultLevelId = "x", Levels = [Level("x", "X"), Level("m", "M")] });

        new LevelUpgrade().Apply(global);

        AgentData agent = global.Agents.Find("a")!;
        string named = global.Agents.Peek().Single(item => item.Name == "Other M").Id;
        Assert.Equal([[new() { EngineId = "e", Model = "opus 5.6", Effort = "high" }, new() { AgentId = named }]], agent.Groups);
        Assert.Equal(("i", "High", (int?)3), (agent.ImageEngineId, agent.ImageQuality, agent.MaxSessions));
    }

    // Whole databases, with what is still in their logs.
    private static async Task Copy(string from, string to)
    {
        foreach (string end in (string[])["", "-wal", "-shm"])
        {
            File.Delete(to + end);
            if (File.Exists(from + end))
            {
                await File.WriteAllBytesAsync(to + end, await File.ReadAllBytesAsync(from + end));
            }
        }
    }

    private sealed record World(Rig Rig, string Daily, string Backed, string Ours, string Change, string Plain, string Chat, string Cycle);
}
