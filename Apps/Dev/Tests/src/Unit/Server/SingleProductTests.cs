namespace Markwardt.Portal.Dev.Tests;

/// <summary>Suites that show only their one product.</summary>
public sealed class SingleProductTests
{
    private static readonly ImportSource source = new() { Url = "https://git.example.test/team/thing.git" };

    [Fact]
    public async Task ANewOneSharesItsNameAndUrlIdWithItsProductAndOpensIt()
    {
        await using Rig rig = await Rig.Create();

        string id = await Make(rig, "Tool Box", "toolbox");

        SuiteView suite = await Suite(rig, id);
        ProductSummary only = Assert.Single(suite.Products);
        Assert.True(suite.IsSingle);
        Assert.Equal(("Tool Box", "toolbox"), (only.Name, only.Address));
        ResolvedAddress opened = await rig.Send("owner", new ResolveAddress { Path = "toolbox" });
        Assert.Equal((AddressKind.Product, only.Id, only.Address), (opened.Kind, opened.Id, opened.Path));
        Assert.True((await rig.Send("owner", new ListSuites())).Suites.Single(item => item.Id == id).IsSingle);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = id, Name = "Other", Kind = ProductKind.Rolling }));
    }

    [Fact]
    public async Task ADashStandsForItsProductBelowTheSuite()
    {
        await using Rig rig = await Rig.Create();
        string id = await Make(rig, "Tool Box", "toolbox");
        ProductSummary only = Assert.Single((await Suite(rig, id)).Products);
        string line = (await rig.Send("owner", new GetProduct { ProductId = only.Id })).Lines[0].Id;
        string change = (await rig.Send("owner", new AddChange { ProductId = only.Id, LineId = line, Discussion = "Wrong." })).Id;

        ChangeSummary summary = (await rig.Change(change)).Summary;

        Assert.Equal(("toolbox/-/changes/1", "toolbox", "toolbox"), (summary.Address, summary.ProductAddress, summary.LineAddress));
        Assert.Equal("toolbox/-/files", Assert.Single((await rig.Send("owner", new GetProduct { ProductId = only.Id })).Lines).FilesAddress);
        foreach (string path in (string[])[summary.Address, "toolbox/toolbox/changes/1"])
        {
            Assert.Equal((change, summary.Address), await Found(rig, path));
        }

        Assert.Equal((only.Id, "toolbox"), await Found(rig, "toolbox/-"));
        Assert.Equal((line, "toolbox/-/files"), await Found(rig, "toolbox/-/files"));

        // With the mode off such an address still opens what it did, until either is renamed.
        await rig.Send("owner", new SetSingleProduct { SuiteId = id, IsSingle = false });
        Assert.Equal((change, "toolbox/toolbox/changes/1"), await Found(rig, "toolbox/-/changes/1"));
        await rig.Send("owner", new SetSuiteUrlId { SuiteId = id, UrlId = "box" });
        await Assert.ThrowsAsync<DevException>(() => Found(rig, "box/-/changes/1"));
    }

    private static async Task<(string Id, string Path)> Found(Rig rig, string path)
    {
        ResolvedAddress found = await rig.Send("owner", new ResolveAddress { Path = path });
        return (found.Id, found.Path);
    }

    [Fact]
    public async Task OneThatCannotBeMadeLeavesNoSuite()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CreateRepository)] = _ => throw new DevException("No room.");

        await Assert.ThrowsAsync<DevException>(() => Make(rig, "Tool"));

        Assert.Equal([rig.SuiteId], (await rig.Send("owner", new ListSuites())).Suites.Select(item => item.Id));
        await Until(async () => (await rig.Spaces.Items("repositories")).Count == 1);
        Assert.Contains(rig.Worker.Of<DeleteSuiteData>(), item => item.Suite.Id != rig.SuiteId);
    }

    [Theory]
    [InlineData("v1", "https://git.example.test/a.git")]
    [InlineData("", "http://git.example.test/a.git")]
    public async Task AWrongVersionOrRepositoryIsRefusedBeforeAFolderIsMade(string version, string url)
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite
        {
            Name = "Tool",
            Single = new() { Kind = ProductKind.Maintained, StartingVersion = version, Import = new() { Url = url } },
        }));

        Assert.Single(await rig.Spaces.Items("repositories"));
    }

    [Fact]
    public async Task AnImportedOneHasItsProductOnceImported()
    {
        await using Rig rig = await Rig.Create();
        TaskCompletionSource fetching = Hold(rig);

        string id = await Make(rig, "Tool", "tool", import: source);

        SuiteView waiting = await Suite(rig, id);
        Assert.Equal((0, "Tool"), (waiting.Products.Count, Assert.Single(waiting.Imports).Name));
        Assert.True(Assert.Single((await rig.Send("owner", new ListSuites())).Suites, suite => suite.Id == id).IsImporting);
        Assert.Equal(AddressKind.Suite, (await rig.Send("owner", new ResolveAddress { Path = "tool" })).Kind);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetSuiteState { SuiteId = id, State = LifeState.Retired }));

        // What the suite is renamed to meanwhile, its product is called.
        SuiteSettings settings = await rig.Send("owner", new GetSuiteSettings { SuiteId = id });
        await Save(rig, id, settings, "Box");
        await rig.Send("owner", new SetSuiteUrlId { SuiteId = id, UrlId = "box" });
        fetching.SetResult();
        await Until(async () => (await Suite(rig, id)).Imports.Count == 0);

        Assert.False(Assert.Single((await rig.Send("owner", new ListSuites())).Suites, suite => suite.Id == id).IsImporting);
        ProductSummary only = Assert.Single((await Suite(rig, id)).Products);
        Assert.Equal(("Box", "box"), (only.Name, only.Address));
        Assert.Equal("Tool", (await rig.Send("owner", new GetProduct { ProductId = only.Id })).Folder);
    }

    [Fact]
    public async Task ACancelledImportLeavesNoSuite()
    {
        await using Rig rig = await Rig.Create();
        TaskCompletionSource fetching = Hold(rig);
        string id = await Make(rig, "Tool", import: source);

        await rig.Send("owner", new CancelProductImport { SuiteId = id, ProductId = Assert.Single((await Suite(rig, id)).Imports).Id });

        fetching.SetResult();
        await Until(async () => (await rig.Send("owner", new ListSuites())).Suites.Count == 1);
        await Until(() => Task.FromResult(!Directory.Exists(rig.SuiteFolder(id))));
        await Assert.ThrowsAsync<DevException>(() => Suite(rig, id));
    }

    [Fact]
    public async Task AFailedImportKeepsItsSuiteToBeTriedAgain()
    {
        await using Rig rig = await Rig.Create();
        string id = await Failing(rig);

        SuiteSummary listed = (await rig.Send("owner", new ListSuites())).Suites.Single(suite => suite.Id == id);
        Assert.Equal((false, true), (listed.IsImporting, listed.HasFailedImport));
        ProductImport failed = Assert.Single((await Suite(rig, id)).Imports);
        Assert.Equal("The repository is empty.", failed.Problem);
        await Until(() => Task.FromResult(rig.Notices.Of("owner").Count > 0));
        PortalNotice told = Assert.Single(rig.Notices.Of("owner"));
        Assert.Equal(("Tool", "The import failed. The repository is empty.", $"_/suites/{id}"), (told.Title, told.Text, told.Path));

        rig.Worker.Answers.Remove(typeof(ImportRepository));
        await rig.Send("owner", new RetryProductImport { SuiteId = id, ProductId = failed.Id, Import = source });
        await Until(async () => (await Suite(rig, id)).Imports.Count == 0);

        Assert.Equal("Tool", Assert.Single((await Suite(rig, id)).Products).Name);
        Assert.False((await rig.Send("owner", new ListSuites())).Suites.Single(suite => suite.Id == id).HasFailedImport);
    }

    [Fact]
    public async Task DeletingAFailedImportRemovesItsSuite()
    {
        await using Rig rig = await Rig.Create();
        string id = await Failing(rig);
        Assert.True(Directory.Exists(rig.SuiteFolder(id)));

        await rig.Send("owner", new CancelProductImport { SuiteId = id, ProductId = Assert.Single((await Suite(rig, id)).Imports).Id });

        await Until(() => Task.FromResult(!Directory.Exists(rig.SuiteFolder(id))));
        await Assert.ThrowsAsync<DevException>(() => Suite(rig, id));
        Assert.Single((await rig.Send("owner", new ListSuites())).Suites);
        Assert.DoesNotContain(rig.Notices.Of("owner"), item => item.Scope == id);
    }

    [Fact]
    public async Task ARestartKeepsOneBeingImportedAsFailed()
    {
        await using Rig rig = await Rig.Create();
        Hold(rig);
        string id = await Make(rig, "Tool", import: source);

        await rig.Restart();
        await rig.Get<IImports>().Recover();

        Assert.Contains("restarted", Assert.Single((await Suite(rig, id)).Imports).Problem);
        Assert.Equal(2, (await rig.Send("owner", new ListSuites())).Suites.Count);
    }

    [Fact]
    public async Task TurningItOnMakesOneOfWhatBothLevelsHave()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", ProductId = rig.ProductId, Role = Role.Developer });
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Source = Source.Members, Visibility = Visibility.Public });
        string label = (await rig.Send("manager", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = "", Name = "UI", Color = "red", ProductId = rig.ProductId } })).Id;
        ProductView before = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId });
        SingleProductPreview preview = await rig.Send("owner", new PreviewSingleProduct { SuiteId = rig.SuiteId });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetSingleProduct { SuiteId = rig.SuiteId, IsSingle = true }));

        TextResult shown = await Turn(rig, true);

        Assert.Equal(("App", "Suite", before.Address, shown.Text), (preview.ProductName, preview.Name, preview.Address, preview.NewAddress));
        RoleChange change = Assert.Single(preview.Roles);
        Assert.Equal(("reporter", Role.Reporter, Role.Developer), (change.User.Id, change.From, change.To));
        ProductView product = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId });
        Assert.Equal(("Suite", "App", true), (product.Name, product.Folder, product.IsSingle));
        Assert.Null(product.Source);
        Assert.Null(product.Visibility);
        Assert.Equal((Source.Members, Visibility.Public), (product.SuiteSource, product.SuiteVisibility));
        Member member = (await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Members.Single(item => item.User.Id == "reporter");
        Assert.Equal(Role.Developer, member.Role);
        Assert.Empty(member.Overrides);
        Assert.Null(Assert.Single((await Suite(rig, rig.SuiteId)).Labels, item => item.Id == label).ProductId);
    }

    [Fact]
    public async Task TheProductsOwnSettingsAreTheSuites()
    {
        await using Rig rig = await Rig.Create();
        await Turn(rig, true);
        string product = rig.ProductId;

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetProductName { ProductId = product, Name = "Other" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetProductUrlId { ProductId = product, UrlId = "other" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetProductAccess { ProductId = product, Visibility = Visibility.Public }));
        await rig.Send("owner", new SaveAgentDefault { SuiteId = rig.SuiteId, ProductId = product, Default = new() { Use = DefaultUse.Merges, Groups = [[rig.AgentId]] } });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetProductState { ProductId = product, State = LifeState.Retired }));

        // Naming the product names the suite.
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", ProductId = product, Role = Role.Developer });
        string label = (await rig.Send("manager", new SaveLabel { SuiteId = rig.SuiteId, Label = new() { Id = "", Name = "UI", Color = "red", ProductId = product } })).Id;

        Assert.Equal(Role.Developer, (await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId })).Members.Single(item => item.User.Id == "reporter").Role);
        Assert.Null(Assert.Single((await Suite(rig, rig.SuiteId)).Labels, item => item.Id == label).ProductId);
        SuiteAgentsView agents = await rig.Send("owner", new GetSuiteAgents { SuiteId = rig.SuiteId });
        Assert.Empty(agents.Products);
        Assert.Equal([[rig.AgentId]], agents.Defaults.Single(item => item.Use == DefaultUse.Merges).Groups);
    }

    [Fact]
    public async Task ChangingItsNameOrUrlIdChangesBoth()
    {
        await using Rig rig = await Rig.Create();
        await Turn(rig, true);

        await Save(rig, rig.SuiteId, await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId }), "Renamed");
        TextResult address = await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = "renamed" });

        ProductView product = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId });
        Assert.Equal(("Renamed", "renamed", "renamed", "App"), (product.Name, product.UrlId, product.Address, product.Folder));
        Assert.Equal(product.Address, address.Text);

        TextResult page = await Turn(rig, false);

        Assert.Equal("renamed", page.Text);
        SuiteView suite = await Suite(rig, rig.SuiteId);
        Assert.False(suite.IsSingle);
        Assert.Equal(("Renamed", "Renamed"), (suite.Name, Assert.Single(suite.Products).Name));
        await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Second", Kind = ProductKind.Rolling });
    }

    [Fact]
    public async Task OnlyASuiteWithOneActiveProductAndNoImportCanBeOne()
    {
        await using Rig rig = await Rig.Create();
        string second = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Second", Kind = ProductKind.Rolling })).Id;
        await Assert.ThrowsAsync<DevException>(() => Turn(rig, true));

        await rig.Send("owner", new SetProductState { ProductId = second, State = LifeState.Retired });
        Hold(rig);
        string third = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Third", Kind = ProductKind.Rolling, Import = source })).Id;
        await Assert.ThrowsAsync<DevException>(() => Turn(rig, true));

        await rig.Send("owner", new CancelProductImport { SuiteId = rig.SuiteId, ProductId = third });
        await Turn(rig, true);
    }

    [Fact]
    public async Task ARetiredProductHoldingTheSuitesNameOrUrlIdRefusesIt()
    {
        await using Rig rig = await Rig.Create();
        string second = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Suite", Kind = ProductKind.Rolling })).Id;
        await rig.Send("owner", new SetProductState { ProductId = second, State = LifeState.Retired });
        await Assert.ThrowsAsync<DevException>(() => Turn(rig, true));

        await rig.Send("owner", new SetProductName { ProductId = second, Name = "Old" });
        await Turn(rig, true);

        await Assert.ThrowsAsync<DevException>(async () => await Save(rig, rig.SuiteId, await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId }), "Old"));
    }

    [Fact]
    public async Task ItIsRefusedWhereNoOwnerWouldBeLeft()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "owner", ProductId = rig.ProductId, Role = Role.Manager });

        await Assert.ThrowsAsync<DevException>(() => Turn(rig, true));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new PreviewSingleProduct { SuiteId = rig.SuiteId }));
    }

    [Fact]
    public async Task RetiredProductsKeepWhatHeldOnThemAndRestoringOneTurnsItOff()
    {
        await using Rig rig = await Rig.Create();
        string second = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Second", Kind = ProductKind.Rolling })).Id;
        await rig.Send("owner", new SetProductState { ProductId = second, State = LifeState.Retired });
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "reporter", ProductId = rig.ProductId, Role = Role.Developer });
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, Visibility = Visibility.Public });
        await Turn(rig, true);

        ProductView retired = await rig.Send("owner", new GetProduct { ProductId = second });
        Assert.Equal((true, Visibility.Private), (retired.IsSingle, retired.Visibility ?? retired.SuiteVisibility));
        MembersView members = await rig.Send("owner", new GetMembers { SuiteId = rig.SuiteId, ProductId = second });
        Assert.Equal(Role.Reporter, members.Members.Single(item => item.User.Id == "reporter").ProductRole);

        await rig.Send("owner", new SetProductState { ProductId = second, State = LifeState.Active });

        Assert.False((await Suite(rig, rig.SuiteId)).IsSingle);
    }

    [Fact]
    public async Task SearchNamesNoProduct()
    {
        await using Rig rig = await Rig.Create();
        await rig.Report();
        await Turn(rig, true);

        SearchResults found = await rig.Send("owner", new Search { SuiteId = rig.SuiteId, Text = "Something" });

        Assert.StartsWith("#1 ", Assert.Single(found.Results).Title);
    }

    private static async Task<string> Make(Rig rig, string name, string urlId = "", ImportSource? import = null)
        => (await rig.Send("owner", new CreateSuite
        {
            Name = name,
            UrlId = urlId,
            Single = new() { Kind = ProductKind.Rolling, Import = import },
        })).Id;

    private static Task<SuiteView> Suite(Rig rig, string id)
        => rig.Send("owner", new GetSuite { SuiteId = id });

    private static Task<TextResult> Turn(Rig rig, bool single)
        => rig.Send("owner", new SetSingleProduct { SuiteId = rig.SuiteId, IsSingle = single });

    private static Task<Done> Save(Rig rig, string id, SuiteSettings settings, string name)
        => rig.Send("owner", new SaveSuiteSettings
        {
            SuiteId = id,
            Name = name,
            Source = settings.Source,
            Visibility = settings.Visibility,
        });

    // A single product suite whose import has failed.
    private static async Task<string> Failing(Rig rig)
    {
        rig.Worker.Answers[typeof(ImportRepository)] = _ => throw new DevException("The repository is empty.");
        string id = await Make(rig, "Tool", import: source);
        await Until(async () => (await Suite(rig, id)).Imports.All(import => import.Problem is not null));
        return id;
    }

    private static TaskCompletionSource Hold(Rig rig)
    {
        TaskCompletionSource held = new();
        rig.Worker.Held[typeof(ImportRepository)] = held.Task;
        return held;
    }

    private static async Task Until(Func<Task<bool>> done)
    {
        Stopwatch time = Stopwatch.StartNew();

        while (!await done())
        {
            Assert.True(time.Elapsed < TimeSpan.FromSeconds(20), "It never happened.");
            await Task.Delay(20);
        }
    }
}
