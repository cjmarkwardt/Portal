namespace Markwardt.Portal.Dev.Tests;

public sealed class PermissionTests
{
    [Theory]
    [InlineData("reporter", false, false, false)]
    [InlineData("developer", true, true, false)]
    [InlineData("manager", true, true, true)]
    [InlineData("owner", true, true, true)]
    public async Task EachRoleHasWhatTheOnesBelowItHave(string user, bool files, bool ai, bool releases)
    {
        await using Rig rig = await Rig.Create();

        ProductView product = await rig.Send(user, new GetProduct { ProductId = rig.ProductId });

        Assert.Contains(PermissionKeys.Report, product.Can);
        Assert.Equal(files, product.Can.Contains(PermissionKeys.SeeFiles));
        Assert.Equal(ai, product.Can.Contains(PermissionKeys.RunAi));
        Assert.Equal(releases, product.Can.Contains(PermissionKeys.ManageReleases));
    }

    [Theory]
    [InlineData("outsider")]
    [InlineData(null)]
    public async Task WhoHasNoRoleSeesNothingOfAProduct(string? user)
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetProduct { ProductId = rig.ProductId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new GetChange { ChangeId = change }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new ListFiles { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" }));
        Assert.Empty(rig.Worker.Of<ListTree>());
    }

    [Fact]
    public async Task WhoMaySeeChangesButNotFilesGetsNoSource()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetChangedFiles { ChangeId = change }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetFileDiff { ChangeId = change, Path = "a.cs" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new GetFileDiff { ChangeId = change, Path = "../a.cs" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new ReadFile { Target = new() { ProductId = rig.ProductId, ChangeId = change }, Path = "a.cs" }));

        Assert.Empty(rig.Worker.Of<ReadTreeFile>());
        Assert.Empty(rig.Worker.Of<DiffFile>());
    }

    [Theory]
    [InlineData("reporter")]
    [InlineData("outsider")]
    public async Task OnlyDevelopersSendPrompts(string user)
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new SendPrompt { ChangeId = change, Text = "Do it." }));

        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
    }

    [Fact]
    public async Task ARoleSetOnAProductReplacesTheSuitesThereHigherOrLower()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;

        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", ProductId = rig.ProductId, Role = Role.Manager });
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", ProductId = rig.ProductId, Role = Role.None });

        Assert.Contains(PermissionKeys.ManageReleases, (await rig.Send("reporter", new GetProduct { ProductId = rig.ProductId })).Can);
        Assert.DoesNotContain(PermissionKeys.RunAi, (await rig.Send("reporter", new GetProduct { ProductId = other })).Can);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new GetProduct { ProductId = rig.ProductId }));
        Assert.Contains(PermissionKeys.RunAi, (await rig.Send("developer", new GetProduct { ProductId = other })).Can);
        MembersView suite = await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId });
        Assert.Equal(("App", Role.Manager), Assert.Single(suite.Members.Single(member => member.User.Id == "reporter").Overrides.Select(item => (item.ProductName, item.Role))));

        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", ProductId = rig.ProductId });

        Assert.Contains(PermissionKeys.RunAi, (await rig.Send("developer", new GetProduct { ProductId = rig.ProductId })).Can);
    }

    [Fact]
    public async Task AnOwnerLoweredOnAProductCanStillPutTheirRoleBack()
    {
        await using Rig rig = await Rig.Create();
        SetMemberRole own = new() { SuiteId = rig.SuiteId, UserId = "owner", ProductId = rig.ProductId };

        await rig.Send("owner", own with { Role = Role.None });

        ProductView lowered = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId });
        Assert.Contains(PermissionKeys.ManageMembers, lowered.Can);
        Assert.DoesNotContain(PermissionKeys.SeeChanges, lowered.Can);
        Assert.DoesNotContain(PermissionKeys.SeeFiles, lowered.Can);
        await rig.Send("owner", own);
        Assert.Contains(PermissionKeys.RunAi, (await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Can);
    }

    [Fact]
    public async Task ADeveloperOfOneProductAloneWorksOnItWithTheSuitesEngines()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new AddMember { SuiteId = rig.SuiteId, UserId = "outsider", Role = Role.None });
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "outsider", ProductId = rig.ProductId, Role = Role.Developer });
        string change = await rig.Report();

        await rig.Send("outsider", new SendPrompt { ChangeId = change, Text = "Fix it." });

        Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
    }

    [Theory]
    [InlineData("developer", "reporter", Role.Reporter, false)]
    [InlineData("manager", "reporter", Role.Developer, true)]
    [InlineData("manager", "reporter", Role.Manager, false)]
    [InlineData("manager", "manager", Role.Developer, false)]
    [InlineData("manager", "owner", Role.Developer, false)]
    [InlineData("owner", "manager", Role.Owner, true)]
    public async Task RolesAreGivenAndTakenOnlyBelowOnesOwn(string user, string member, Role role, bool may)
    {
        await using Rig rig = await Rig.Create();

        foreach (string? product in (string?[])[null, rig.ProductId])
        {
            SetMemberRole set = new() { SuiteId = rig.SuiteId, UserId = member, ProductId = product, Role = role };
            if (may)
            {
                await rig.Send(user, set);
            }
            else
            {
                await Assert.ThrowsAsync<DevException>(() => rig.Send(user, set));
            }
        }
    }

    [Fact]
    public async Task AManagerOfOneProductGivesRolesOnItAlone()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", ProductId = rig.ProductId, Role = Role.Manager });

        await rig.Send("developer", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", ProductId = rig.ProductId, Role = Role.Developer });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", Role = Role.Developer }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RemoveMember { SuiteId = rig.SuiteId, UserId = "reporter" }));
        MembersView members = await rig.Send("developer", new GetMembers { SuiteId = rig.SuiteId, ProductId = rig.ProductId });
        Assert.Equal([Role.None, Role.Reporter, Role.Developer, Role.Host], members.Members.Single(item => item.User.Id == "reporter").Roles);
        Assert.Empty(members.Members.Single(item => item.User.Id == "manager").Roles);
    }

    [Fact]
    public async Task ASuiteKeepsAnOwner()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "owner", Role = Role.Manager }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "owner", Role = (Role)9 }));
    }

    [Fact]
    public async Task SourceOpenToAnyoneGivesItAndItsChangesToReadWithoutSigningIn()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Source = Source.Everyone, Visibility = Visibility.Public });

        ProductView product = await rig.Send(null, new GetProduct { ProductId = rig.ProductId });
        Assert.Equal(new[] { PermissionKeys.Download, PermissionKeys.SeeChanges, PermissionKeys.SeeFiles }.Order(), product.Can.Order());
        await rig.Send(null, new ListFiles { Target = new() { ProductId = rig.ProductId, LineId = rig.LineId }, Path = "" });
        await rig.Send(null, new GetChange { ChangeId = change });
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new AddComment { ChangeId = change, Text = "Me too." }));
    }

    [Fact]
    public async Task TheSuiteSaysWhoGetsTheSourceUntilAProductDoes()
    {
        await using Rig rig = await Rig.Create();
        SaveSuiteSettings save = new() { SuiteId = rig.SuiteId, Name = "Suite", Visibility = Visibility.Private, Source = Source.Members };

        await rig.Send("owner", save);

        ProductView product = await rig.Send("reporter", new GetProduct { ProductId = rig.ProductId });
        Assert.Contains(PermissionKeys.SeeFiles, product.Can);
        Assert.Equal(Source.Members, product.SuiteSource);
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Source = Source.Developers });
        Assert.DoesNotContain(PermissionKeys.SeeFiles, (await rig.Send("reporter", new GetProduct { ProductId = rig.ProductId })).Can);
        Assert.Contains(PermissionKeys.SeeFiles, (await rig.Send("developer", new GetProduct { ProductId = rig.ProductId })).Can);
    }

    [Theory]
    [InlineData(Visibility.Private, null, false)]
    [InlineData(Visibility.Public, null, true)]
    [InlineData(Visibility.Public, Visibility.Private, false)]
    [InlineData(Visibility.Private, Visibility.Public, true)]
    public async Task APublicProductGivesItsReleasesToAnyone(Visibility suite, Visibility? product, bool open)
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveSuiteSettings { SuiteId = rig.SuiteId, Name = "Suite", Source = Source.Developers, Visibility = suite });
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = product });

        if (open)
        {
            Assert.Equal([PermissionKeys.Download], (await rig.Send(null, new GetProduct { ProductId = rig.ProductId })).Can);
        }
        else
        {
            await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new GetProduct { ProductId = rig.ProductId }));
        }
    }

    [Fact]
    public async Task OnlyAnOwnerSaysWhoGetsAProduct()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Public }));
    }

    [Fact]
    public async Task WhatAProductUsesIsNeverKeptFromThoseWhoGetItsSource()
    {
        await using Rig rig = await Rig.Create();
        string library = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Library", Kind = ProductKind.Maintained })).Id;
        string used = (await rig.Send("owner", new GetProduct { ProductId = library })).Lines[0].Id;
        await rig.Send("manager", new SetLineUses { LineId = rig.LineId, UsedLineIds = [used] });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Source = Source.Members }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", ProductId = library, Role = Role.Reporter }));
        await rig.Send("owner", new SetProductAccess { ProductId = library, Source = Source.Members });
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Source = Source.Members });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetProductAccess { ProductId = library }));
    }

    [Fact]
    public async Task EngineKeysAreNeverGivenOut()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SaveEngine { RunnerId = rig.Runner.Id, Engine = new() { Id = "", Name = "Keyed", Provider = ProviderKind.Claude, ApiKey = "secret-key" } });

        RunnersView runners = await rig.Send("owner", new GetRunners());

        Assert.All(runners.Runners[0].Engines, engine => Assert.Null(engine.Engine.ApiKey));
        Assert.Contains(runners.Runners[0].Engines, engine => engine.Engine.UsesApiKey);
    }
}
