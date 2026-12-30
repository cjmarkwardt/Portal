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
            SourceRole = settings.SourceRole,
            IsPublic = settings.IsPublic,
            IsOpen = isOpen,
            StatusMinutes = settings.StatusMinutes,
            BackupLocation = settings.BackupLocation,
            BackupHours = settings.BackupHours,
        };

    private static Task<Done> Product(Rig rig, bool? isOpen, string user = "owner", Role? source = null)
        => rig.Send(user, new SetProductAccess { ProductId = rig.ProductId, SourceRole = source, IsOpen = isOpen });

    [Fact]
    public async Task ItIsOffToBeginWith()
    {
        await using Rig rig = await Rig.Create();

        Assert.False((await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).IsOpen);
        await Assert.ThrowsAsync<DevException>(() => rig.Report("outsider"));
        Assert.Empty((await rig.Send("outsider", new ListSuites())).Suites);
    }

    [Fact]
    public async Task AnySignedInUserDoesWhatAReporterMay()
    {
        await using Rig rig = await Rig.Create();
        await Open(rig);

        string change = await rig.Report("outsider");
        await rig.Send("outsider", new AddComment { ChangeId = change, Text = "More." });

        ChangeView view = await rig.Change(change, "outsider");
        Assert.Equal((await rig.Change(change, "reporter")).Can.Order(), view.Can.Order());
        Assert.Equal("More.", Assert.Single(view.Comments).Text);
        Assert.Equal(rig.SuiteId, Assert.Single((await rig.Send("outsider", new ListSuites())).Suites).Id);
        Assert.Equal(AddressKind.Suite, (await rig.Send("outsider", new ResolveAddress { Path = $"suites/{rig.SuiteId}" })).Kind);
        Assert.True(Assert.Single((await rig.Send("outsider", new GetSuite { SuiteId = rig.SuiteId })).Products).CanReport);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new SendPrompt { ChangeId = change, Text = "Do it." }));
    }

    [Fact]
    public async Task SuchUsersAreNoMembers()
    {
        await using Rig rig = await Rig.Create();
        await Open(rig);
        await rig.Report("outsider");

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
        await rig.Report("outsider");

        await Open(rig);
        await Product(rig, false);

        await Assert.ThrowsAsync<DevException>(() => rig.Report("outsider"));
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
        await Product(rig, null, source: Role.Reporter);
        string library = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Library", Kind = ProductKind.Maintained })).Id;
        await rig.Send("owner", new SetProductAccess { ProductId = library, SourceRole = Role.Reporter });
        string used = (await rig.Send("owner", new GetProduct { ProductId = library })).Lines[0].Id;
        await rig.Send("owner", new SetLineUses { LineId = rig.LineId, UsedLineIds = [used] });

        await Assert.ThrowsAsync<DevException>(() => Product(rig, true, source: Role.Reporter));
    }

    [Fact]
    public async Task ASingleProductSuiteHasOneSettingWhichTheProductsBecomes()
    {
        await using Rig rig = await Rig.Create();
        await Product(rig, true);

        await rig.Send("owner", new SetSingleProduct { SuiteId = rig.SuiteId, IsSingle = true });

        Assert.True((await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).IsOpen);
        await rig.Report("outsider");
    }
}
