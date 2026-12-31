namespace Markwardt.Portal.Dev.Tests;

public sealed class AddressTests
{
    [Fact]
    public async Task WhatIsNotGivenAUrlIdGetsAGeneratedOne()
    {
        await using Rig rig = await Rig.Create();

        SuiteView suite = await Suite(rig);
        ProductView product = await Product(rig, rig.ProductId);

        Assert.True(Guid.TryParse(suite.UrlId, out _));
        Assert.True(Guid.TryParse(product.UrlId, out _));
        Assert.NotEqual(rig.SuiteId, suite.UrlId);
        Assert.Equal(suite.UrlId, suite.Address);
        Assert.Equal($"{suite.UrlId}/{product.UrlId}", product.Address);
        Assert.Equal($"{product.Address}/lines/0.1", product.Lines[0].Address);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("-leading")]
    [InlineData("trailing-")]
    [InlineData("under_score")]
    [InlineData("a/b")]
    [InlineData("abcdefghijabcdefghijabcdefghijabcdefghijk")]
    public async Task AUrlIdOfTheWrongFormIsRefusedAndNoFolderIsMade(string urlId)
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Other", UrlId = urlId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling, UrlId = urlId }));

        Assert.Single(await rig.Spaces.Items("repositories"));
        Assert.Empty(rig.Worker.Of<CreateRepository>().Skip(1));
    }

    [Fact]
    public async Task AUrlIdMayBeARandomGuidButNotAnothersPermanentIdentifier()
    {
        await using Rig rig = await Rig.Create();
        string random = Guid.NewGuid().ToString("n");

        await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = random });

        Assert.Equal(random, (await Suite(rig)).Address);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Other", UrlId = rig.SuiteId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling, UrlId = rig.ProductId }));
        Assert.Single(await rig.Spaces.Items("repositories"));
    }

    [Fact]
    public async Task ASuiteUrlIdIsOfOneSuiteAndAProductUrlIdOfOneProductInItsSuite()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = " Orchard " });
        await rig.Send("owner", new SetProductUrlId { ProductId = rig.ProductId, UrlId = "harvest" });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "orchard" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling, UrlId = "harvest" }));
        string other = (await rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "meadow" })).Id;
        string same = (await rig.Send("owner", new CreateProduct { SuiteId = other, Name = "Other", Kind = ProductKind.Rolling, UrlId = "harvest" })).Id;

        Assert.Equal("meadow/harvest", (await Product(rig, same)).Address);
    }

    [Fact]
    public async Task EveryAddressOfAThingResolvesToItsReadableOne()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        string change = await rig.Report();

        ResolvedAddress[] found =
        [
            await Find(rig, "orchard/harvest/changes/1"),
            await Find(rig, $"_/changes/{change}"),
            await Find(rig, $"{rig.SuiteId}/{rig.ProductId}/changes/{change}"),
        ];

        Assert.All(found, item => Assert.Equal((AddressKind.Change, change, "orchard/harvest/changes/1"), (item.Kind, item.Id, item.Path)));
        Assert.Equal(rig.SuiteId, (await Find(rig, "orchard")).Id);
        Assert.Equal(rig.ProductId, (await Find(rig, $"_/products/{rig.ProductId}")).Id);
        ResolvedAddress files = await Find(rig, $"_/lines/{rig.LineId}/files");
        Assert.Equal((AddressKind.Line, true, "orchard/harvest/lines/0.1/files"), (files.Kind, files.IsFiles, files.Path));
        Assert.Equal(rig.LineId, (await Find(rig, files.Path)).Id);
    }

    [Theory]
    [InlineData("nowhere")]
    [InlineData("suites/orchard/products/nothing")]
    [InlineData("orchard/harvest/changes/2")]
    [InlineData("orchard/harvest/lines/9.9")]
    [InlineData("orchard/harvest/releases/9.9.9")]
    [InlineData("orchard/files")]
    [InlineData("orchard/harvest/members")]
    [InlineData("suites/orchard")]
    [InlineData("_/nowhere")]
    [InlineData("_")]
    [InlineData("_/changes/nothing")]
    public async Task AnAddressOfNothingIsRefused(string path)
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => Find(rig, path));
    }

    [Theory]
    [InlineData("css")]
    [InlineData("js")]
    [InlineData("agents")]
    [InlineData("runners")]
    [InlineData("changes")]
    [InlineData("files")]
    [InlineData("portal")]
    public async Task NoUrlIdIsKeptForDevsOwnPages(string name)
    {
        await using Rig rig = await Rig.Create();

        await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = name });
        await rig.Send("owner", new SetProductUrlId { ProductId = rig.ProductId, UrlId = name });

        Assert.Equal((AddressKind.Suite, rig.SuiteId), ((await Find(rig, name)).Kind, (await Find(rig, name)).Id));
        Assert.Equal(rig.ProductId, (await Find(rig, $"{name}/{name}")).Id);
        Assert.Equal(rig.LineId, (await Find(rig, $"{name}/{name}/lines/0.1/files")).Id);
    }

    [Fact]
    public async Task WhoMayNotSeeASuiteLearnsNothingFromItsAddresses()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        string change = await rig.Report();

        foreach (string path in (string[])["orchard", "orchard/harvest/changes/1", $"_/changes/{change}", $"_/products/{rig.ProductId}"])
        {
            await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ResolveAddress { Path = path }));
        }

        DevException real = await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ResolveAddress { Path = "orchard" }));
        DevException unknown = await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ResolveAddress { Path = "nowhere" }));
        Assert.Equal(unknown.Message, real.Message);
    }

    [Fact]
    public async Task RenamingBreaksOldAddressesButNotPermanentOnesAndFreesTheName()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = "mine" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetProductUrlId { ProductId = rig.ProductId, UrlId = "mine" }));

        string suite = (await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = "grove" })).Text;
        string product = (await rig.Send("owner", new SetProductUrlId { ProductId = rig.ProductId, UrlId = "pick" })).Text;

        Assert.Equal(("grove", "grove/pick"), (suite, product));
        await Assert.ThrowsAsync<DevException>(() => Find(rig, "orchard"));
        await Assert.ThrowsAsync<DevException>(() => Find(rig, "grove/harvest"));
        Assert.Equal(product, (await Find(rig, $"_/products/{rig.ProductId}")).Path);
        await rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "orchard" });
        Assert.NotEqual(rig.SuiteId, (await Find(rig, "orchard")).Id);
    }

    [Fact]
    public async Task EachProductNumbersItsOwnChangesAndUsesNoNumberTwice()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;
        string line = (await rig.Send("owner", new GetProduct { ProductId = other })).Lines[0].Id;

        string first = await rig.Report();
        string second = await rig.Report();
        string elsewhere = (await rig.Send("owner", new AddChange { ProductId = other, LineId = line, Discussion = "Elsewhere." })).Id;
        await rig.Send("developer", new CancelChange { ChangeId = second });
        await rig.Send("owner", new DeleteChange { ChangeId = second });
        await rig.Restart();
        string third = await rig.Report();

        Assert.Equal((1, 1, 3), ((await rig.Change(first)).Summary.Number, (await rig.Change(elsewhere)).Summary.Number, (await rig.Change(third)).Summary.Number));
        Assert.Equal((await rig.Change(elsewhere)).Summary.ProductAddress, (await rig.Change(elsewhere)).Summary.LineAddress);
    }

    [Fact]
    public async Task SearchAndNoticesSayWhichProductANumberIsOf()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        await rig.Report();

        SearchResult result = Assert.Single((await rig.Send("owner", new Search { SuiteId = rig.SuiteId, Text = "wrong" })).Results);

        Assert.Equal(("App #1 Something is wrong", "orchard/harvest/changes/1"), (result.Title, result.Url));
    }

    [Fact]
    public async Task AVersionOpensTheReleaseThatCameOutOfTheAttemptsAtIt()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        await rig.Merged();
        string failed = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;
        await rig.Ran(false, isBroken: true);
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        string made = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;
        await rig.Ran();
        string version = (await rig.Send("manager", new GetRelease { ReleaseId = made })).Summary.Version;
        string readable = $"orchard/harvest/releases/{version}";

        Assert.Equal(version, (await rig.Send("manager", new GetRelease { ReleaseId = failed })).Summary.Version);
        Assert.Equal(made, (await Find(rig, readable)).Id);
        Assert.Equal(readable, (await Find(rig, $"_/releases/{made}")).Path);
        ResolvedAddress older = await Find(rig, $"_/releases/{failed}");
        Assert.Equal((failed, $"_/releases/{failed}"), (older.Id, older.Path));
        Assert.Equal($"_/releases/{failed}/files", (await Find(rig, $"_/releases/{failed}/files")).Path);
    }

    [Fact]
    public async Task WhatWasSavedWithoutUrlIdsGetsThemOnceAndKeepsThem()
    {
        await using Rig rig = await Rig.Create();
        await rig.Report();
        await rig.Store.Run(() =>
        {
            SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
            suite.Data.UrlId = string.Empty;
            ProductData product = suite.Products.Find(rig.ProductId)!;
            (product.UrlId, product.NextNumber) = (string.Empty, 0);
        });

        await rig.Restart();
        SuiteView first = await Suite(rig);
        string product = (await Product(rig, rig.ProductId)).UrlId;
        await rig.Restart();
        string change = await rig.Report();

        Assert.NotEmpty(first.UrlId);
        Assert.NotEmpty(product);
        Assert.Equal((first.UrlId, product), ((await Suite(rig)).UrlId, (await Product(rig, rig.ProductId)).UrlId));
        Assert.Equal(2, (await rig.Change(change)).Summary.Number);
    }

    [Fact]
    public async Task RestoringInPlaceKeepsTheAddressesAndNumbersOfNow()
    {
        await using Rig rig = await Rig.Create();
        string backup = await rig.BackUp();
        await Name(rig);

        // Nothing may run while a suite is restored, and a report starts work.
        await rig.Send("developer", new CancelChange { ChangeId = await rig.Report() });
        await rig.Pump();

        await rig.Admin(new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup });
        string change = await rig.Report();

        Assert.Equal("orchard/harvest/changes/2", (await rig.Change(change)).Summary.Address);
    }

    [Fact]
    public async Task ASuiteRestoredAfterItsUrlIdWasTakenGetsAnother()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        string backup = await rig.BackUp();
        Directory.Delete(rig.SuiteFolder(), true);
        await rig.Restart();
        await rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "orchard" });

        await rig.Admin(new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup });

        SuiteView restored = await rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId });
        Assert.NotEqual("orchard", restored.UrlId);
    }

    private static async Task Name(Rig rig)
    {
        await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = "orchard" });
        await rig.Send("owner", new SetProductUrlId { ProductId = rig.ProductId, UrlId = "harvest" });
    }

    private static Task<ResolvedAddress> Find(Rig rig, string path)
        => rig.Send("owner", new ResolveAddress { Path = path });

    private static Task<SuiteView> Suite(Rig rig)
        => rig.Send("owner", new GetSuite { SuiteId = rig.SuiteId });

    private static Task<ProductView> Product(Rig rig, string id)
        => rig.Send("owner", new GetProduct { ProductId = id });
}
