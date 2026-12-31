namespace Markwardt.Portal.Dev.Tests;

public sealed class OpenReportingTests
{
    private static async Task Open(Rig rig)
    {
        SuiteSettings settings = await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId });
        await rig.Send("owner", Save(rig, settings, true));
    }

    private static SaveSuiteSettings Save(Rig rig, SuiteSettings settings, bool isOpen)
        => new()
        {
            SuiteId = rig.SuiteId,
            Name = settings.Name,
            Source = settings.Source,
            Visibility = isOpen ? Visibility.Open : Visibility.Private,
            StatusMinutes = settings.StatusMinutes,
        };

    private static Task<Done> Product(Rig rig, bool? isOpen, string user = "owner", Source? source = null)
        => rig.Send(user, new SetProductAccess
        {
            ProductId = rig.ProductId,
            Source = source,
            Visibility = isOpen is null ? null : isOpen.Value ? Visibility.Open : Visibility.Private,
        });

    [Fact]
    public async Task ItIsOffToBeginWith()
    {
        await using Rig rig = await Rig.Create();

        Assert.Equal(Visibility.Private, (await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).Visibility);
        await Assert.ThrowsAsync<DevException>(() => rig.Reported("outsider"));
        Assert.Empty((await rig.Send("outsider", new ListSuites())).Suites);
    }

    [Fact]
    public async Task AnySignedInUserDoesWhatAReporterMay()
    {
        await using Rig rig = await Rig.Create();
        await Open(rig);

        string change = await rig.Reported("outsider");
        await rig.Send("outsider", new AddComment { ChangeId = change, Text = "More." });

        ChangeView view = await rig.Change(change, "outsider");
        Assert.Equal((await rig.Change(change, "reporter")).Can.Order(), view.Can.Order());
        Assert.Equal("More.", Assert.Single(view.Comments).Text);
        Assert.Equal(rig.SuiteId, Assert.Single((await rig.Send("outsider", new ListSuites())).Suites).Id);
        Assert.Equal(AddressKind.Suite, (await rig.Send("outsider", new ResolveAddress { Path = $"_/suites/{rig.SuiteId}" })).Kind);
        Assert.True(Assert.Single((await rig.Send("outsider", new GetSuite { SuiteId = rig.SuiteId })).Products).CanReport);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new SendPrompt { ChangeId = change, Text = "Do it." }));
    }

    [Fact]
    public async Task SuchUsersAreNoMembers()
    {
        await using Rig rig = await Rig.Create();
        await Open(rig);
        await rig.Reported("outsider");

        MembersView members = await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId });

        Assert.DoesNotContain(members.Members, member => member.User.Id == "outsider");
        SuiteView suite = await rig.Send("outsider", new GetSuite { SuiteId = rig.SuiteId });
        Assert.Equal((false, null), (suite.IsMember, suite.RoleName));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new GetMembers { SuiteId = rig.SuiteId }));
    }

    [Fact]
    public async Task AVisitorStillSeesNothing()
    {
        await using Rig rig = await Rig.Create();
        await Open(rig);
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new GetChange { ChangeId = change }));
    }

    [Fact]
    public async Task AProductFollowsTheSuiteUnlessItSaysOtherwise()
    {
        await using Rig rig = await Rig.Create();
        await Product(rig, true);
        await rig.Reported("outsider");

        await Open(rig);
        await Product(rig, false);

        await Assert.ThrowsAsync<DevException>(() => rig.Reported("outsider"));
    }

    [Fact]
    public async Task OnlyOwnersSetIt()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => Product(rig, true, "manager"));
    }

    [Fact]
    public async Task SourceAccessStaysAsItIs()
    {
        await using Rig rig = await Rig.Create();
        await Open(rig);
        FileTarget target = new() { ProductId = rig.ProductId, LineId = rig.LineId };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ListFiles { Target = target, Path = "" }));
        Assert.DoesNotContain(PermissionKeys.SeeFiles, (await rig.Send("outsider", new GetProduct { ProductId = rig.ProductId })).Can);
    }

    [Fact]
    public async Task AProductAnyoneMayReportOnOnlyUsesWhatTheyAllGetTheSourceOf()
    {
        await using Rig rig = await Rig.Create();
        await Product(rig, null, source: Source.Members);
        string library = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Library", Kind = ProductKind.Maintained })).Id;
        await rig.Send("owner", new SetProductAccess { ProductId = library, Source = Source.Members });
        string used = (await rig.Send("owner", new GetProduct { ProductId = library })).Lines[0].Id;
        await rig.Send("owner", new SetLineUses { LineId = rig.LineId, UsedLineIds = [used] });

        await Assert.ThrowsAsync<DevException>(() => Product(rig, true, source: Source.Members));
    }

    [Fact]
    public async Task ASingleProductSuiteHasOneSettingWhichTheProductsBecomes()
    {
        await using Rig rig = await Rig.Create();
        await Product(rig, true);

        await rig.Send("owner", new SetSingleProduct { SuiteId = rig.SuiteId, IsSingle = true });

        Assert.Equal(Visibility.Open, (await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).Visibility);
        await rig.Reported("outsider");
    }
}
