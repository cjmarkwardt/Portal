namespace Markwardt.Portal.Dev.Tests;

/// <summary>An open page is told of what it shows and of nothing else.</summary>
public sealed class WatchTests
{
    [Fact]
    public async Task AChangesPageHearsOfThatChangeAndNotOfAnother()
    {
        await using Rig rig = await Rig.Create();
        string mine = await rig.Report();
        string other = await rig.Report();
        Watched page = new() { ChangeId = mine };

        Assert.True(await Hears(rig, page, () => rig.Send("owner", new AddComment { ChangeId = mine, Text = "Well." })));
        Assert.False(await Hears(rig, page, () => rig.Send("owner", new AddComment { ChangeId = other, Text = "Well." })));
        Assert.True(await Hears(rig, new() { SuiteId = rig.SuiteId }, () => rig.Send("owner", new AddComment { ChangeId = other, Text = "Well." })));
        Assert.True(await Hears(rig, new() { ProductId = rig.ProductId }, () => rig.Send("owner", new AddComment { ChangeId = other, Text = "Well." })));
        Assert.True(await Hears(rig, new(), () => rig.Send("owner", new AddComment { ChangeId = other, Text = "Well." })));
    }

    [Fact]
    public async Task LookingAtAChangeTellsListsAndNotItsPage()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        Assert.False(await Hears(rig, new() { ChangeId = change }, () => rig.Send("owner", new MarkSeen { ChangeId = change })));
        await rig.Send("owner", new AddComment { ChangeId = change, Text = "Well." });
        Assert.True(await Hears(rig, new() { SuiteId = rig.SuiteId }, () => rig.Send("manager", new MarkSeen { ChangeId = change })));
    }

    [Fact]
    public async Task AJournalHearsOfNotesAndOfTheChangesTheyComeFromAndOnlyForDevelopers()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        Watched page = new() { JournalsOfId = rig.SuiteId };
        AddNote note = new() { SuiteId = rig.SuiteId, Text = "Well." };

        Assert.True(await Hears(rig, page, () => rig.Send("developer", note)));
        Assert.False(await Hears(rig, page, () => rig.Send("developer", note), "reporter"));
        Assert.False(await Hears(rig, new() { SuiteId = rig.SuiteId }, () => rig.Send("developer", note)));
        Assert.True(await Hears(rig, page, () => rig.Send("developer", new CancelChange { ChangeId = change })));
    }

    [Fact]
    public async Task WorkTellsTheChangesPageAndTheListOnlyWhenTheStateIsAnother()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        Assert.True(await Hears(rig, new() { SuiteId = rig.SuiteId }, () => rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." })));
        Assert.True(await Hears(rig, new() { ChangeId = change }, () => rig.Complete(change)));
    }

    [Fact]
    public async Task AChangesPageHearsOfWhatItWaitsOn()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string next = await rig.Report();
        await rig.Send("owner", new SetDependency { ChangeId = next, OnChangeId = first, Strict = true });

        Assert.True(await Hears(rig, new() { ChangeId = next }, () => rig.Send("owner", new CancelChange { ChangeId = first })));
        Assert.True(await Hears(rig, new() { ChangeId = first }, () => rig.Send("owner", new SetTitle { ChangeId = next, Title = "Another" })));
    }

    [Fact]
    public async Task ASettingOfTheSuiteTellsEveryPageInIt()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        foreach (Watched page in (Watched[])[new() { ChangeId = change }, new() { ProductId = rig.ProductId }, new() { SuiteId = rig.SuiteId }, new() { HelpId = rig.SuiteId }, new() { IsOwn = true }, new()])
        {
            Assert.True(await Hears(rig, page, () => rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", Role = Role.Developer })), $"{page}");
            await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", Role = Role.Reporter });
        }
    }

    [Fact]
    public async Task NobodyHearsOfWhatTheyMayNotSee()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        foreach (Watched page in (Watched[])[new() { ChangeId = change }, new() { ProductId = rig.ProductId }, new() { SuiteId = rig.SuiteId }, new() { HelpId = rig.SuiteId }, new()])
        {
            foreach (string? user in (string?[])["outsider", null])
            {
                Assert.False(await Hears(rig, page, () => rig.Send("owner", new AddComment { ChangeId = change, Text = "Well." }), user), $"{user} {page}");
            }
        }

        // Being let in is what they may have been waiting for.
        Assert.True(await Hears(rig, new() { ChangeId = change }, () => rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "outsider", Role = Role.Reporter }), "outsider"));
    }

    [Fact]
    public async Task ATickWithNothingToDoTellsNobody()
    {
        await using Rig rig = await Rig.Create();
        await rig.Report();
        await rig.Merged();
        await rig.Tick();
        long before = rig.Get<IVersions>().Current;

        await rig.Tick();

        Assert.Equal(before, rig.Get<IVersions>().Current);
    }

    private static async Task<bool> Hears(Rig rig, Watched page, Func<Task> act, string? user = "owner")
    {
        long before = rig.Get<IVersions>().Current;
        WaitResult first = await rig.Send(user, new WaitChanges { After = 0, Watched = [page] });
        Assert.Equal(before, first.Version);
        await act();
        IReadOnlyCollection<string> topics = await rig.Store.Run(() => rig.Get<IWatches>().Of(page, new() { User = user is null ? null : new PortalUser { Id = user, Email = "", Name = user, IsVerified = true }, AppUrl = Rig.AppUrl, PortalUrl = "https://portal.test/" }));
        return (await rig.Get<IVersions>().Wait(before, [topics], TimeSpan.Zero)).Changed.Count > 0;
    }
}
