namespace Markwardt.Portal.Dev.Tests;

public sealed class TrackingTests
{
    private static async Task<bool> Tracks(Rig rig, string user)
        => (await rig.Send(user, new ListSuites())).Suites.Single().Tracked;

    private static async Task<IReadOnlyList<string>> Trackers(Rig rig, string user)
        => [.. (await rig.Send(user, new GetMembers { SuiteId = rig.SuiteId })).Trackers.Select(person => person.Id)];

    private static async Task<IReadOnlyList<string>> Told(Rig rig, string user)
        => [.. (await rig.Send(user, new GetNotifications())).Notifications.Select(item => item.Text)];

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

    [Fact]
    public async Task AFollowingReporterIsToldOfCommentsAndTheStepsAChangeTakesButNotOfTheAiWork()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Reported();
        await rig.Send("developer", new OpenChange { ChangeId = id });
        await rig.Send("developer", new AddComment { ChangeId = id, Text = "Looking." });
        await rig.Send("developer", new SetLine { ChangeId = id, LineId = rig.LineId });
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        await rig.Complete(id);
        await rig.Send("developer", new SetComplete { ChangeId = id, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = id });
        await rig.Complete(id, JobKind.Merge);

        IReadOnlyList<string> reporter = await Told(rig, "reporter");

        Assert.Equal(new[] { "Merged", "Opened", "developer commented" }.Order(StringComparer.Ordinal), reporter.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task UnfollowingEndsTheNotices()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Reported();
        Assert.True((await rig.Change(id, "reporter")).Summary.Followed);

        await rig.Send("reporter", new SetFollowing { ChangeId = id, Followed = false });
        await rig.Send("developer", new CancelChange { ChangeId = id });

        Assert.Empty(await Told(rig, "reporter"));
    }
}
