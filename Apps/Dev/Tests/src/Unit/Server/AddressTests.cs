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
        Assert.Equal($"suites/{suite.UrlId}", suite.Address);
        Assert.Equal($"suites/{suite.UrlId}/products/{product.UrlId}", product.Address);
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
        string folder = Path.Combine(rig.Folder, "other");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Other", UrlId = urlId, Location = folder }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling, UrlId = urlId }));

        Assert.False(Directory.Exists(folder));
        Assert.Empty(rig.Worker.Of<CreateRepository>().Skip(1));
    }

    [Fact]
    public async Task AUrlIdMayBeARandomGuidButNotAnothersPermanentIdentifier()
    {
        await using Rig rig = await Rig.Create();
        string random = Guid.NewGuid().ToString("n");
        string folder = Path.Combine(rig.Folder, "other");

        await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = random });

        Assert.Equal($"suites/{random}", (await Suite(rig)).Address);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Other", UrlId = rig.SuiteId, Location = folder }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling, UrlId = rig.ProductId }));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task ASuiteUrlIdIsOfOneSuiteAndAProductUrlIdOfOneProductInItsSuite()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = " Orchard " });
        await rig.Send("owner", new SetProductUrlId { ProductId = rig.ProductId, UrlId = "harvest" });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "orchard", Location = Path.Combine(rig.Folder, "other") }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling, UrlId = "harvest" }));
        string other = (await rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "meadow", Location = Path.Combine(rig.Folder, "other") })).Id;
        string same = (await rig.Send("owner", new CreateProduct { SuiteId = other, Name = "Other", Kind = ProductKind.Rolling, UrlId = "harvest" })).Id;

        Assert.Equal("suites/meadow/products/harvest", (await Product(rig, same)).Address);
    }

    [Fact]
    public async Task EveryAddressOfAThingResolvesToItsReadableOne()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        string change = await rig.Report();

        ResolvedAddress[] found =
        [
            await Find(rig, "suites/orchard/products/harvest/changes/1"),
            await Find(rig, $"changes/{change}"),
            await Find(rig, $"suites/{rig.SuiteId}/products/{rig.ProductId}/changes/{change}"),
        ];

        Assert.All(found, item => Assert.Equal((AddressKind.Change, change, "suites/orchard/products/harvest/changes/1"), (item.Kind, item.Id, item.Path)));
        Assert.Equal(rig.SuiteId, (await Find(rig, "suites/orchard")).Id);
        Assert.Equal(rig.ProductId, (await Find(rig, $"products/{rig.ProductId}")).Id);
        ResolvedAddress files = await Find(rig, $"lines/{rig.LineId}/files");
        Assert.Equal((AddressKind.Line, true, "suites/orchard/products/harvest/lines/0.1/files"), (files.Kind, files.IsFiles, files.Path));
        Assert.Equal(rig.LineId, (await Find(rig, files.Path)).Id);
    }

    [Theory]
    [InlineData("suites/nowhere")]
    [InlineData("suites/orchard/products/nothing")]
    [InlineData("suites/orchard/products/harvest/changes/2")]
    [InlineData("suites/orchard/products/harvest/lines/9.9")]
    [InlineData("suites/orchard/products/harvest/releases/9.9.9")]
    [InlineData("suites/orchard/files")]
    [InlineData("suites/orchard/members")]
    [InlineData("changes/nothing")]
    public async Task AnAddressOfNothingIsRefused(string path)
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => Find(rig, path));
    }

    [Fact]
    public async Task WhoMayNotSeeASuiteLearnsNothingFromItsAddresses()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        string change = await rig.Report();

        foreach (string path in (string[])["suites/orchard", "suites/orchard/products/harvest/changes/1", $"changes/{change}", $"products/{rig.ProductId}"])
        {
            await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ResolveAddress { Path = path }));
        }

        DevException real = await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ResolveAddress { Path = "suites/orchard" }));
        DevException unknown = await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ResolveAddress { Path = "suites/nowhere" }));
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

        Assert.Equal(("suites/grove", "suites/grove/products/pick"), (suite, product));
        await Assert.ThrowsAsync<DevException>(() => Find(rig, "suites/orchard"));
        await Assert.ThrowsAsync<DevException>(() => Find(rig, "suites/grove/products/harvest"));
        Assert.Equal(product, (await Find(rig, $"products/{rig.ProductId}")).Path);
        await rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "orchard", Location = Path.Combine(rig.Folder, "other") });
        Assert.NotEqual(rig.SuiteId, (await Find(rig, "suites/orchard")).Id);
    }

    [Fact]
    public async Task EachProductNumbersItsOwnChangesAndUsesNoNumberTwice()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Other", Kind = ProductKind.Rolling })).Id;
        string line = (await rig.Send("owner", new GetProduct { ProductId = other })).Lines[0].Id;

        string first = await rig.Report();
        string second = await rig.Report();
        string elsewhere = (await rig.Send("owner", new ReportChange { ProductId = other, LineId = line, Discussion = "Elsewhere." })).Id;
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

        Assert.Equal(("App #1 Something is wrong", "suites/orchard/products/harvest/changes/1"), (result.Title, result.Url));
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
        string readable = $"suites/orchard/products/harvest/releases/{version}";

        Assert.Equal(version, (await rig.Send("manager", new GetRelease { ReleaseId = failed })).Summary.Version);
        Assert.Equal(made, (await Find(rig, readable)).Id);
        Assert.Equal(readable, (await Find(rig, $"releases/{made}")).Path);
        ResolvedAddress older = await Find(rig, $"releases/{failed}");
        Assert.Equal((failed, $"releases/{failed}"), (older.Id, older.Path));
        Assert.Equal($"releases/{failed}/files", (await Find(rig, $"releases/{failed}/files")).Path);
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
        await rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId });
        string backup = (await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).Backups[0];
        await Name(rig);

        // Nothing may run while a suite is restored, and a report starts work.
        await rig.Send("developer", new CancelChange { ChangeId = await rig.Report() });
        await rig.Pump();

        await rig.Send("owner", new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup });
        string change = await rig.Report();

        Assert.Equal("suites/orchard/products/harvest/changes/2", (await rig.Change(change)).Summary.Address);
    }

    [Fact]
    public async Task ASuiteRestoredAfterItsUrlIdWasTakenGetsAnotherAndSaysSo()
    {
        await using Rig rig = await Rig.Create();
        await Name(rig);
        await rig.Send("owner", new BackupNow { SuiteId = rig.SuiteId });
        string backup = (await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId })).Backups[0];
        string lost = Path.Combine(rig.Folder, "suite");
        Directory.Delete(lost, true);
        await rig.Restart();
        await rig.Send("owner", new CreateSuite { Name = "Other", UrlId = "orchard", Location = Path.Combine(rig.Folder, "other") });

        string id = (await rig.Send("owner", new RestoreBackup { BackupFolder = Path.Combine(rig.Folder, "backup", rig.SuiteId, backup), Location = lost })).Id;

        SuiteView restored = await rig.Send("owner", new GetSuite { SuiteId = id });
        Assert.NotEqual("orchard", restored.UrlId);
        Assert.Contains((await rig.Send("owner", new GetNotifications())).Notifications, notice => notice.Title == "Suite: new URL ID");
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
