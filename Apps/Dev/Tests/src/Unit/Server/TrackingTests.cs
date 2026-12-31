namespace Markwardt.Portal.Dev.Tests;

public sealed class TrackingTests
{
    private static async Task<bool> Tracks(Rig rig, string user)
        => (await rig.Send(user, new ListSuites())).Suites.Single().Tracked;

    private static async Task<IReadOnlyList<string>> Trackers(Rig rig, string user)
        => [.. (await rig.Send(user, new GetMembers { SuiteId = rig.SuiteId })).Trackers.Select(person => person.Id)];

    [Fact]
    public async Task BeingAddedTracksASuiteAndUntrackingLastsUntilTheNextVisit()
    {
        await using Rig rig = await Rig.Create();
        Assert.True(await Tracks(rig, "reporter"));

        await rig.Send("reporter", new SetSuiteTracked { SuiteId = rig.SuiteId, Tracked = false });
        Assert.False(await Tracks(rig, "reporter"));
        await rig.Send("reporter", new GetSuite { SuiteId = rig.SuiteId });

        Assert.True(await Tracks(rig, "reporter"));
    }

    [Fact]
    public async Task CreatingASuiteTracksIt()
    {
        await using Rig rig = await Rig.Create();

        string made = (await rig.Send("owner", new CreateSuite { Name = "Second" })).Id;

        Assert.True((await rig.Send("owner", new ListSuites())).Suites.Single(suite => suite.Id == made).Tracked);
    }

    [Fact]
    public async Task ASuiteTheUserMayNotSeeIsNotTracked()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new SetSuiteTracked { SuiteId = rig.SuiteId, Tracked = true }));
    }

    [Fact]
    public async Task ManagersSeeWhoTracksASuiteAndDevelopersDoNot()
    {
        await using Rig rig = await Rig.Create();

        Assert.Contains("reporter", await Trackers(rig, "manager"));
        Assert.Empty(await Trackers(rig, "developer"));
    }
}
