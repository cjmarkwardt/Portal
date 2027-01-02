namespace Markwardt.Portal.Dev.Tests;

public sealed class SignInTests
{
    private static async Task<string> Added(Rig rig, string name, string? signInOf = null, string? key = null)
        => (await rig.Send("owner", new SaveEngine { RunnerId = rig.Runner.Id, Engine = new() { Id = "", Name = name, Provider = ProviderKind.Claude, SignInOf = signInOf, ApiKey = key } })).Id;

    private static EngineData Engine(Rig rig, string id)
        => rig.Store.Global.Engines.Find(id)!;

    [Fact]
    public async Task EachNewSubscriptionEngineSignsInOnItsOwnUnlessToldToShare()
    {
        await using Rig rig = await Rig.Create();

        string first = await Added(rig, "First");
        string second = await Added(rig, "Second");
        string third = await Added(rig, "Third", signInOf: first);
        string keyed = await Added(rig, "Keyed", key: "secret");

        Assert.NotNull(Engine(rig, first).SignInId);
        Assert.NotEqual(Engine(rig, first).SignInId, Engine(rig, second).SignInId);
        Assert.Equal(Engine(rig, first).SignInId, Engine(rig, third).SignInId);
        Assert.Null(Engine(rig, keyed).SignInId);

        await rig.Send("owner", new EngineAccount { EngineId = first, Action = ProviderAction.SignIn });

        RunnerQuery asked = Assert.Single(rig.Runner.Asked, query => query.Kind == RunnerQueryKind.Account);
        Assert.Equal((ProviderAction.SignIn, Engine(rig, first).SignInId), (asked.Action, asked.SignInId));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new EngineAccount { EngineId = first }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new EngineAccount { EngineId = keyed, Action = ProviderAction.SignIn }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new EngineAccount { EngineId = first, Action = ProviderAction.Forget }));
    }

    [Fact]
    public async Task ASignInIsRemovedOnceNoEngineUsesIt()
    {
        await using Rig rig = await Rig.Create();
        string first = await Added(rig, "First");
        string shared = await Added(rig, "Shared", signInOf: first);
        string signIn = Engine(rig, first).SignInId!;
        IEnumerable<(string?, string?)> Forgotten() => rig.Runner.Controls.Where(control => control.Kind == RunnerJobKind.Forget).Select(control => (control.EngineId, control.SignInId));

        await rig.Send("owner", new RemoveEngine { EngineId = first });
        await rig.Send("owner", new RemoveEngine { EngineId = shared });

        Assert.Equal([(first, null), (shared, signIn)], Forgotten());
    }

    [Fact]
    public async Task AnEngineItsRunnerSaysIsSignedOutTakesNoWorkAndItsOwnerIsAnsweredSo()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.Answers[RunnerQueryKind.Account] = query => new() { QueryId = query.Id, Account = new() { Provider = query.Provider, IsInstalled = true, IsSignedIn = false } };
        await rig.Send("owner", new EngineAccount { EngineId = rig.EngineId, Action = ProviderAction.SignOut });
        string change = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Tick();

        ChangeView view = await rig.Change(change);
        Assert.Equal((ChangeState.Paused, "Waiting: its agent needs logging in, a key or an update."), (view.Summary.State, view.Pause!.Reason));
        Assert.True(Engine(rig, rig.EngineId).IsOwnerTold);
        Assert.Contains(rig.Notices.Of("owner"), notice => notice.Kind == "needs" && notice.Path == "_/runners");
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
    }

    [Fact]
    public async Task AnEngineWhoseToolIsTooOldTakesNoWorkAndItsOwnerIsToldToUpdateIt()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
        RunnerRig runner = await RunnerRig.Register(rig, "developer");
        string engine = await runner.Engine("developer");
        string agent = await rig.AddAgent("Mine", "developer", [[engine]]);
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
        async Task<EngineInfo> Shown()
            => (await rig.Send("developer", new GetRunners())).Runners.Single().Engines.Single().Engine;
        string? Told()
            => rig.Notices.Of("developer").LastOrDefault(notice => notice.Title == "Mine")?.Text;

        await runner.Tell([engine]);
        await rig.Tick();
        Assert.Equal((true, false, "The text engine is logged out"), ((await Shown()).NeedsSignIn, (await Shown()).NeedsUpdate, Told()));

        // Another lack is told too, though the engine was unready before.
        await runner.Tell([engine], engine);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Tick();
        Assert.Equal((false, true, "The text engine needs Claude installed or updated"), ((await Shown()).NeedsSignIn, (await Shown()).NeedsUpdate, Told()));
        Assert.Equal("Waiting: its agent needs logging in, a key or an update.", (await rig.Change(change)).Pause!.Reason);

        await runner.Tell([]);
        await rig.Tick();
        Assert.Null(Told());
        Assert.False((await Shown()).NeedsUpdate);
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
    }
}
