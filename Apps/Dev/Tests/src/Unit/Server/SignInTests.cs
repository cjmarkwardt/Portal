namespace Markwardt.Portal.Dev.Tests;

public sealed class SignInTests
{
    private static async Task<string> Added(Rig rig, string name, string? signInOf = null, string? key = null)
        => (await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = name, Provider = ProviderKind.Claude, SignInOf = signInOf, ApiKey = key } })).Id;

    private static EngineData Engine(Rig rig, string id)
        => rig.Get<IStore>().Suite(rig.SuiteId)!.Data.Engines.Single(engine => engine.Id == id);

    private static void Answer(Rig rig)
        => rig.Worker.Answers[typeof(RunProviderAction)] = request => new ProviderList { Providers = [new() { Provider = ((RunProviderAction)request).Provider, IsInstalled = true }] };

    [Fact]
    public async Task EachNewSubscriptionEngineSignsInOnItsOwnUnlessToldToShare()
    {
        await using Rig rig = await Rig.Create();
        Answer(rig);

        string first = await Added(rig, "First");
        string second = await Added(rig, "Second");
        string third = await Added(rig, "Third", signInOf: first);
        string keyed = await Added(rig, "Keyed", key: "secret");

        Assert.NotNull(Engine(rig, first).SignInId);
        Assert.NotEqual(Engine(rig, first).SignInId, Engine(rig, second).SignInId);
        Assert.Equal(Engine(rig, first).SignInId, Engine(rig, third).SignInId);
        Assert.Null(Engine(rig, keyed).SignInId);

        await rig.Send("owner", new EngineAccount { SuiteId = rig.SuiteId, EngineId = first, Action = ProviderAction.SignIn });

        RunProviderAction asked = Assert.Single(rig.Worker.Of<RunProviderAction>());
        Assert.Equal((ProviderAction.SignIn, Engine(rig, first).SignInId), (asked.Action, asked.SignIn));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new EngineAccount { SuiteId = rig.SuiteId, EngineId = first }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new EngineAccount { SuiteId = rig.SuiteId, EngineId = keyed }));
    }

    [Fact]
    public async Task ASignInIsRemovedOnceNoEngineUsesIt()
    {
        await using Rig rig = await Rig.Create();
        Answer(rig);
        string first = await Added(rig, "First");
        string shared = await Added(rig, "Shared", signInOf: first);
        string signIn = Engine(rig, first).SignInId!;

        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = first });
        Assert.DoesNotContain(rig.Worker.Of<RunProviderAction>(), request => request.Action == ProviderAction.Forget);

        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = shared });
        Assert.Equal(signIn, Assert.Single(rig.Worker.Of<RunProviderAction>(), request => request.Action == ProviderAction.Forget).SignIn);
    }

    [Fact]
    public async Task OnlyAnAdministratorSignsTheServersOwnInOrOut()
    {
        await using Rig rig = await Rig.Create();
        Answer(rig);
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "outsider", Role = Role.Owner });
        string engine = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0].Id;

        await rig.Send("outsider", new EngineAccount { SuiteId = rig.SuiteId, EngineId = engine });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new EngineAccount { SuiteId = rig.SuiteId, EngineId = engine, Action = ProviderAction.SignOut }));
        await rig.Send("owner", new EngineAccount { SuiteId = rig.SuiteId, EngineId = engine, Action = ProviderAction.SignOut });

        Assert.Null(rig.Worker.Of<RunProviderAction>()[^1].SignIn);
    }
}
