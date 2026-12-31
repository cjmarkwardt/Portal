namespace Markwardt.Portal.Dev.Tests;

/// <summary>What an account nobody has given anything may do: every request there is, against a suite it is no part of.</summary>
public sealed class NewAccountTests
{
    // What is the account's own, or says no more than a stranger is told. Each new request is refused until listed here.
    private static readonly string[] open =
    [
        nameof(GetSession), nameof(GetNotifications), nameof(ReadNotifications), nameof(GetAgents), nameof(GetRunners),
        nameof(CreatePairing), nameof(ListSuites), nameof(Unsubscribe), nameof(WaitChanges), nameof(GetHelp),
    ];

    [Fact]
    public async Task ANewAccountIsRefusedEveryRequestThatIsNotItsOwn()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        Dictionary<string, string> known = new()
        {
            ["SuiteId"] = rig.SuiteId,
            ["ProductId"] = rig.ProductId,
            ["LineId"] = rig.LineId,
            ["ChangeId"] = change,
            ["UserId"] = "developer",
        };
        Caller caller = new() { User = rig.AddUser("new"), AppUrl = Rig.AppUrl, PortalUrl = "https://portal.test/", SessionId = "session-new" };
        List<Type> requests = [.. typeof(GetSession).Assembly.GetExportedTypes()
            .Where(type => !type.IsAbstract && type.GetInterfaces().Any(item => item.IsGenericType && item.GetGenericTypeDefinition() == typeof(IRequest<>)))];
        List<string> answered = [];

        foreach (Type type in requests)
        {
            object request = Filled(type, known);
            try
            {
                await rig.Get<IRpc>().Handle(type.Name, JsonSerializer.Serialize(request, type, DevJson.Options), caller);
                answered.Add(type.Name);
            }
            catch (DevException)
            {
            }
        }

        Assert.True(requests.Count > 100, requests.Count.ToString(CultureInfo.InvariantCulture));
        Assert.Empty(answered.Except(open));
        Assert.Empty((await rig.Send("new", new ListSuites())).Suites);
        Assert.Empty((await rig.Send("new", new GetAgents())).Agents);
        Assert.Empty((await rig.Send("new", new GetRunners())).Runners);
        Assert.Empty((await rig.Send("new", new GetNotifications())).Notifications);
        Assert.Equal(2, (await rig.Send("owner", new ListSuites())).Suites.Count + (await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId })).Products.Count);
    }

    // A request as its web app would send one, naming what there is, so that only who asks can be what it is refused for.
    private static object Filled(Type type, IReadOnlyDictionary<string, string> known)
    {
        object made = Activator.CreateInstance(type)!;
        foreach (System.Reflection.PropertyInfo property in type.GetProperties().Where(property => property.CanWrite))
        {
            if (property.PropertyType == typeof(string))
            {
                property.SetValue(made, known.GetValueOrDefault(property.Name, string.Empty));
            }
            else if (property.PropertyType.IsClass && property.PropertyType.Assembly == type.Assembly && property.PropertyType.GetConstructor(Type.EmptyTypes) is not null)
            {
                property.SetValue(made, Filled(property.PropertyType, known));
            }
        }

        return made;
    }
}
