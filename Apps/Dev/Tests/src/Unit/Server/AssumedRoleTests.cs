namespace Markwardt.Portal.Dev.Tests;

public sealed class AssumedRoleTests
{
    [Theory]
    [InlineData(Role.Manager, true, true, false)]
    [InlineData(Role.Developer, true, false, false)]
    [InlineData(Role.Reporter, false, false, false)]
    public async Task ALowerRoleTakesAwayWhatItLacksUntilItIsLeft(Role role, bool files, bool releases, bool settings)
    {
        await using Rig rig = await Rig.Create();

        ProductView lowered = await rig.As("owner", role, new GetProduct { ProductId = rig.ProductId });

        Assert.Equal(files, lowered.Can.Contains(PermissionKeys.SeeFiles));
        Assert.Equal(releases, lowered.Can.Contains(PermissionKeys.ManageReleases));
        Assert.Equal(settings, lowered.Can.Contains(PermissionKeys.SuiteSettings));
        ProductView own = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId });
        Assert.Contains(PermissionKeys.SuiteSettings, own.Can);
    }

    [Fact]
    public async Task WhatALowerRoleMayNotDoIsRefused()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.As("owner", Role.Reporter, new SendPrompt { ChangeId = change, Text = "Do it." }));
        await Assert.ThrowsAsync<DevException>(() => rig.As("owner", Role.Manager, new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Public }));

        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
    }

    [Fact]
    public async Task NoRoleShowsWhatSomeoneWithoutOneSees()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.As("owner", Role.None, new GetProduct { ProductId = rig.ProductId }));
        await Assert.ThrowsAsync<DevException>(() => rig.As("owner", Role.None, new GetSuite { SuiteId = rig.SuiteId }));
        await Assert.ThrowsAsync<DevException>(() => rig.As("owner", Role.None, new GetMembers { SuiteId = rig.SuiteId }));
        Assert.Empty((await rig.As("owner", Role.None, new ListSuites())).Suites);

        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Public });
        SuiteView page = await rig.As("owner", Role.None, new GetSuite { SuiteId = rig.SuiteId });
        Assert.False(page.IsMember);
        Assert.Null(page.RoleName);
    }

    [Fact]
    public async Task ItCapsRolesSetOnProductsToo()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", ProductId = rig.ProductId, Role = Role.Manager });

        ProductView product = await rig.As("reporter", Role.Developer, new GetProduct { ProductId = rig.ProductId });
        SuiteView suite = await rig.As("reporter", Role.Developer, new GetSuite { SuiteId = rig.SuiteId });

        Assert.Contains(PermissionKeys.RunAi, product.Can);
        Assert.DoesNotContain(PermissionKeys.ManageReleases, product.Can);
        Assert.Equal("Reporter", suite.RoleName);
        Assert.Equal([Role.Host, Role.Developer, Role.Reporter, Role.None], suite.Assumable);
    }

    [Theory]
    [InlineData(Role.Developer)]
    [InlineData(Role.Owner)]
    public async Task ItNeverGivesAnything(Role role)
    {
        await using Rig rig = await Rig.Create();

        ProductView product = await rig.As("developer", role, new GetProduct { ProductId = rig.ProductId });

        Assert.DoesNotContain(PermissionKeys.ManageReleases, product.Can);
        Assert.Null((await rig.As("developer", role, new GetSession())).Assumed);
    }

    [Fact]
    public async Task TheSessionSaysItWithWhatCanBeTakenInstead()
    {
        await using Rig rig = await Rig.Create();

        Session session = await rig.As("owner", Role.Developer, new GetSession());

        Assert.Equal(rig.SuiteId, session.Assumed!.SuiteId);
        Assert.Equal("Suite", session.Assumed.SuiteName);
        Assert.Equal(Role.Developer, session.Assumed.Role);
        Assert.Equal([Role.Manager, Role.Host, Role.Developer, Role.Reporter, Role.None], session.Assumed.Lower);
    }

    [Theory]
    [InlineData("manager", null)]
    [InlineData("owner", "another")]
    public async Task OneKeptForSomeoneElseOrAnotherSuiteDoesNothing(string keptFor, string? suiteId)
    {
        await using Rig rig = await Rig.Create();
        Assumption kept = new() { UserId = keptFor, SuiteId = suiteId ?? rig.SuiteId, Role = Role.None };

        ProductView product = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId }, kept);

        Assert.Contains(PermissionKeys.SuiteSettings, product.Can);
    }

    [Fact]
    public async Task APortalAdminLosesTheWaysAroundTheRole()
    {
        await using Rig rig = await Rig.Create();
        rig.AddUser("admin", isAdmin: true);
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "admin", Role = Role.Developer });
        Assert.True((await rig.Send("admin", new GetSuite { SuiteId = rig.SuiteId })).CanTakeOwnership);

        Assert.False((await rig.As("admin", Role.Reporter, new GetSuite { SuiteId = rig.SuiteId })).CanTakeOwnership);
        await Assert.ThrowsAsync<DevException>(() => rig.As("admin", Role.Reporter, new TakeOwnership { SuiteId = rig.SuiteId }));
        await Assert.ThrowsAsync<DevException>(() => rig.As("admin", Role.None, new GetSuite { SuiteId = rig.SuiteId }));
    }

    [Fact]
    public async Task InviteLinksStayWhileTheirMakerLooksAtALowerRole()
    {
        await using Rig rig = await Rig.Create();
        rig.Invites.Add(new() { Id = "link", Url = "https://portal.test/link" });
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites.Add(new() { Id = "link", Role = Role.Developer, MakerId = "owner" }));

        await rig.As("owner", Role.None, new ListSuites());

        Assert.Single(await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Invites));
        Assert.Single((await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Invites);
    }

    [Theory]
    [InlineData("u:s:Developer", true)]
    [InlineData("u:s:None", true)]
    [InlineData("u:s:Admin", false)]
    [InlineData("u:s:9", false)]
    [InlineData("u:s", false)]
    [InlineData(":s:Developer", false)]
    [InlineData(null, false)]
    public void OnlyAWholeAssumptionIsRead(string? value, bool read)
    {
        Assumption? assumption = Assumption.Read(value);

        Assert.Equal(read, assumption is not null);
        Assert.Equal(read ? value : null, assumption?.Write());
    }
}
