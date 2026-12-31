namespace Markwardt.Portal.Dev.Tests;

public sealed class BanTests
{
    private static readonly string theirs = "203.0.113.7";
    private static readonly string elsewhere = "198.51.100.2";

    private static Task<Done> Ban(Rig rig, string user, string by = "manager")
        => rig.Send(by, new BanUser { SuiteId = rig.SuiteId, UserId = user });

    private static Task<MembersView> Members(Rig rig, string user = "manager")
        => rig.Send(user, new GetMembers { SuiteId = rig.SuiteId });

    private static Task<SuiteView> Open(Rig rig, string? user, string address)
        => rig.From(user, address, new GetSuite { SuiteId = rig.SuiteId });

    private static Task<Done> Public(Rig rig)
        => rig.Send("owner", new SaveSuiteSettings
        {
            SuiteId = rig.SuiteId,
            Name = "Suite",
            Source = Source.Developers,
            Visibility = Visibility.Open,
            StatusMinutes = 5,
        });

    // Banned once they have used the suite from an address of theirs.
    private static async Task BanFrom(Rig rig, string user)
    {
        await Open(rig, user, theirs);
        await Ban(rig, user);
    }

    [Theory]
    [InlineData("developer", "owner")]
    [InlineData("outsider", "manager")]
    public async Task AManagerBansThoseBelowThemAndTheyLoseEverything(string user, string by)
    {
        await using Rig rig = await Rig.Create();
        await Public(rig);
        string change = user == "outsider" ? await rig.Reported(user) : await rig.Report(user);

        await Ban(rig, user, by);

        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetSuite { SuiteId = rig.SuiteId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetChange { ChangeId = change }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetProduct { ProductId = rig.ProductId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Reported(user));
        Assert.Empty((await rig.Send(user, new ListSuites())).Suites);
        MembersView view = await Members(rig);
        Assert.DoesNotContain(view.Members, member => member.User.Id == user);
        Assert.Equal(user, Assert.Single(view.Banned).Id);
        Assert.Equal(user, (await rig.Change(change)).Summary.Reporter.Id);
    }

    [Theory]
    [InlineData("developer", "reporter")]
    [InlineData("developer", "manager")]
    [InlineData("manager", "manager")]
    [InlineData("manager", "owner")]
    public async Task NobodyElseBans(string by, string user)
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => Ban(rig, user, by));

        Assert.Empty((await Members(rig, "owner")).Banned);
    }

    [Fact]
    public async Task TheViewsOfAChangeOfferBanningWhereItMayBeDone()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new AddComment { ChangeId = change, Text = "Mine." });

        ChangeView manager = await rig.Change(change, "manager");
        ChangeView developer = await rig.Change(change, "developer");

        Assert.Equal((true, true), (manager.CanBanReporter, Assert.Single(manager.Comments).CanBan));
        Assert.Equal((false, false), (developer.CanBanReporter, Assert.Single(developer.Comments).CanBan));
    }

    [Fact]
    public async Task TheAddressesTheyUsedAreRefusedSignedInOrNotButNotToAMember()
    {
        await using Rig rig = await Rig.Create();
        await Public(rig);

        await BanFrom(rig, "outsider");
        rig.AddUser("another");

        await Assert.ThrowsAsync<DevException>(() => Open(rig, null, theirs));
        await Assert.ThrowsAsync<DevException>(() => Open(rig, "another", theirs));
        Assert.Empty((await rig.From("another", theirs, new ListSuites())).Suites);
        Assert.NotEmpty((await Open(rig, "reporter", theirs)).Products);
        Assert.NotEmpty((await Open(rig, "another", elsewhere)).Products);
        Assert.Equal("outsider", Assert.Single((await Members(rig)).BannedAddresses).User.Id);
    }

    [Fact]
    public async Task AnAccountAndAnAddressAreUnbannedEachOnItsOwnAndNoRoleComesBack()
    {
        await using Rig rig = await Rig.Create();
        await Public(rig);
        await BanFrom(rig, "developer");

        await rig.Send("manager", new UnbanUser { SuiteId = rig.SuiteId, UserId = "developer" });

        await Assert.ThrowsAsync<DevException>(() => Open(rig, "developer", theirs));
        Assert.False((await Open(rig, "developer", elsewhere)).IsMember);

        string address = Assert.Single((await Members(rig)).BannedAddresses).Id;
        await rig.Send("manager", new UnbanAddress { SuiteId = rig.SuiteId, AddressId = address });

        Assert.NotEmpty((await Open(rig, "developer", theirs)).Products);
        MembersView view = await Members(rig);
        Assert.Equal((0, 0), (view.Banned.Count, view.BannedAddresses.Count));
    }

    [Fact]
    public async Task OnlyTheLatestAddressesAreKept()
    {
        await using Rig rig = await Rig.Create();
        for (int index = 1; index <= 55; index++)
        {
            rig.Time.Pass(TimeSpan.FromMinutes(1));
            await Open(rig, "developer", $"203.0.113.{index}");
        }

        await Ban(rig, "developer");

        Assert.Equal(50, (await Members(rig)).BannedAddresses.Count);
    }

    [Fact]
    public async Task ABannedAccountCannotBeAddedOrJoinByALink()
    {
        await using Rig rig = await Rig.Create();
        await Ban(rig, "outsider");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new AddMember { SuiteId = rig.SuiteId, UserId = "outsider", Role = Role.Reporter }));
        rig.Invites.Add(new() { Id = "link", Url = "https://portal.test/join/link", Joined = ["outsider"] });
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites.Add(new() { Id = "link", Role = Role.Reporter, MakerId = "manager" }));
        MembersView view = await Members(rig);

        Assert.DoesNotContain(view.Members, member => member.User.Id == "outsider");
        Assert.DoesNotContain(view.Addable, person => person.Id == "outsider");
    }

    [Fact]
    public async Task TheyAreToldNothingOfTheSuiteAnyMore()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report("developer");
        await rig.Send("reporter", new AddComment { ChangeId = change, Text = "One." });
        Assert.NotEmpty((await rig.Send("developer", new GetNotifications())).Notifications);

        await Ban(rig, "developer");
        await rig.Send("reporter", new AddComment { ChangeId = change, Text = "Two." });

        Assert.Empty((await rig.Send("developer", new GetNotifications())).Notifications);
    }

    [Fact]
    public async Task AnAdminWhoTakesTheSuiteOverIsUnbanned()
    {
        await using Rig rig = await Rig.Create();
        rig.AddUser("admin", isAdmin: true);
        await Ban(rig, "admin");

        await rig.Send("admin", new TakeOwnership { SuiteId = rig.SuiteId });

        Assert.True((await rig.Send("admin", new GetSuite { SuiteId = rig.SuiteId })).IsMember);
    }

    [Fact]
    public async Task AnAddressIsForgottenAfterAMonthAndABanOfOneAfterThree()
    {
        await using Rig rig = await Rig.Create();
        await Public(rig);
        await Open(rig, "developer", theirs);
        rig.Time.Pass(TimeSpan.FromDays(31));
        await rig.Tick();
        await Ban(rig, "developer");
        Assert.Empty((await Members(rig)).BannedAddresses);

        await rig.Send("manager", new UnbanUser { SuiteId = rig.SuiteId, UserId = "developer" });
        await Open(rig, "developer", elsewhere);
        await Ban(rig, "developer");
        Assert.Single((await Members(rig)).BannedAddresses);
        rig.Time.Pass(TimeSpan.FromDays(91));
        await rig.Tick();

        Assert.Empty((await Members(rig)).BannedAddresses);
    }
}
