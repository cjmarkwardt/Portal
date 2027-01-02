namespace Markwardt.Portal.Dev.Tests;

public sealed class ProductImportTests
{
    private static readonly ImportSource source = new() { Url = "https://git.example.test/team/thing.git", Token = "secret" };

    [Fact]
    public async Task AProductIsNotThereUntilItIsImported()
    {
        await using Rig rig = await Rig.Create();
        TaskCompletionSource fetching = Hold(rig);

        string id = await Import(rig, "Thing", from: source with { Branch = " main " });

        await Until(() => Task.FromResult(rig.Worker.Of<ImportRepository>().Count == 1));
        ImportRepository asked = rig.Worker.Of<ImportRepository>()[0];
        Assert.Equal((id, source.Url, "main", "secret"), (asked.ProductId, asked.Url, asked.Branch, asked.Token));
        SuiteView owner = await Suite(rig);
        Assert.Equal((id, "Thing"), (Assert.Single(owner.Imports).Id, owner.Imports[0].Name));
        Assert.DoesNotContain(owner.Products, product => product.Id == id);
        Assert.Empty((await Suite(rig, "manager")).Imports);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new GetProduct { ProductId = id }));
        await Assert.ThrowsAsync<DevException>(() => Import(rig, "thing"));
        await Assert.ThrowsAsync<DevException>(() => Import(rig, "Other", source with { Url = "http://git.example.test/a.git" }));

        fetching.SetResult();
        await Until(async () => (await Suite(rig)).Imports.Count == 0);

        ProductView made = await rig.Send("owner", new GetProduct { ProductId = id });
        Assert.Equal("Thing", made.Name);
        Assert.Single(made.Lines);
        PortalNotice told = await Told(rig);
        Assert.Equal(("Imported", $"_/products/{id}"), (told.Text, told.Path));
        await rig.Store.Run(() => Assert.DoesNotContain("secret", System.Text.Json.JsonSerializer.Serialize(rig.Store.Global.Outbox.Select(item => item.Json))));
    }

    [Fact]
    public async Task AFailedImportStaysAndSaysWhy()
    {
        await using Rig rig = await Rig.Create();
        Fails(rig);

        string id = await Import(rig, "Thing", from: source with { Branch = "gone", UserName = "me" });
        ProductImport failed = await Failed(rig);

        Assert.Equal((id, "Thing", "The repository is empty."), (failed.Id, failed.Name, failed.Problem));
        Assert.Equal((source.Url, "gone", "me"), (failed.Url, failed.Branch, failed.UserName));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new GetProduct { ProductId = id }));
        PortalNotice told = await Told(rig);
        Assert.Equal(("The import failed. The repository is empty.", $"_/suites/{rig.SuiteId}"), (told.Text, told.Path));
        await Until(() => Task.FromResult(rig.Worker.Of<DeleteRepository>().Any(item => item.ProductId == id)));
        await rig.Store.Run(() => Assert.DoesNotContain("secret", System.Text.Json.JsonSerializer.Serialize(rig.Store.Suite(rig.SuiteId)!.Imports.ToList())));

        // It holds its name until it is deleted.
        await Assert.ThrowsAsync<DevException>(() => Import(rig, "Thing"));
    }

    [Fact]
    public async Task AFailedImportIsTriedAgainWithOtherSettings()
    {
        await using Rig rig = await Rig.Create();
        Fails(rig);
        string id = await Import(rig, "Thing", from: source with { Branch = "gone" });
        await Failed(rig);
        RetryProductImport retry = new() { SuiteId = rig.SuiteId, ProductId = id, Import = source with { Branch = "main", Token = "other" } };
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", retry));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", retry with { Import = source with { Url = "http://git.example.test/a.git" } }));
        TaskCompletionSource fetching = Hold(rig);
        rig.Worker.Answers.Remove(typeof(ImportRepository));

        await rig.Send("owner", retry);

        ProductImport again = Assert.Single((await Suite(rig)).Imports);
        Assert.Equal(("Thing", null, "main"), (again.Name, again.Problem, again.Branch));
        Assert.NotEqual(id, again.Id);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", retry with { ProductId = again.Id }));
        await Until(() => Task.FromResult(rig.Worker.Of<ImportRepository>().Count == 2));
        Assert.Equal((again.Id, "main", "other"), (rig.Worker.Of<ImportRepository>()[1].ProductId, rig.Worker.Of<ImportRepository>()[1].Branch, rig.Worker.Of<ImportRepository>()[1].Token));

        fetching.SetResult();
        await Until(async () => (await Suite(rig)).Imports.Count == 0);
        Assert.Equal("Thing", (await rig.Send("owner", new GetProduct { ProductId = again.Id })).Name);
    }

    [Theory]
    [InlineData("https://git.example.test/team/thing.git", true)]
    [InlineData("https://git.example.test/team/other.git", false)]
    public async Task TheLargeFilesFetchedAreKeptForAnotherTryAtTheSameAddress(string url, bool isSame)
    {
        await using Rig rig = await Rig.Create();
        Fails(rig);
        string id = await Import(rig, "Thing");
        await Failed(rig);
        string kept = rig.Worker.Of<ImportRepository>()[0].FetchedId!;
        await Until(() => Task.FromResult(rig.Worker.Of<DeleteRepository>().Count == 1));
        Assert.Null(rig.Worker.Of<DeleteRepository>()[0].FetchedId);

        await rig.Send("owner", new RetryProductImport { SuiteId = rig.SuiteId, ProductId = id, Import = source with { Url = url } });
        await Until(() => Task.FromResult(rig.Worker.Of<ImportRepository>().Count == 2));
        await Failed(rig);

        string again = rig.Worker.Of<ImportRepository>()[1].FetchedId!;
        Assert.Equal(isSame, again == kept);
        await Until(() => Task.FromResult(rig.Worker.Of<DeleteRepository>().Count(item => item.ProductId == id) == (isSame ? 1 : 2)));
        Assert.Equal(!isSame, rig.Worker.Of<DeleteRepository>().Any(item => item.FetchedId == kept));

        await rig.Send("owner", new CancelProductImport { SuiteId = rig.SuiteId, ProductId = Assert.Single((await Suite(rig)).Imports).Id });
        await Until(() => Task.FromResult(rig.Worker.Of<DeleteRepository>().Any(item => item.FetchedId == again)));
    }

    [Fact]
    public async Task AnImportNeedsRoomAlsoWhenTriedAgain()
    {
        await using Rig rig = await Rig.Create();
        Fails(rig);
        string id = await Import(rig, "Thing");
        await Failed(rig);
        rig.Spaces.Full.Add("repositories");

        DevException refused = await Assert.ThrowsAsync<DevException>(() => Import(rig, "Other"));
        Assert.Equal("There is no room left.", refused.Message);
        refused = await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RetryProductImport { SuiteId = rig.SuiteId, ProductId = id, Import = source }));

        Assert.Equal("There is no room left.", refused.Message);
        Assert.Equal(id, Assert.Single((await Suite(rig)).Imports).Id);
        Assert.Equal(403, (await Assert.ThrowsAsync<DevException>(() => Import(rig, "Other", user: "manager"))).Status);
    }

    [Fact]
    public async Task AFailedImportIsDeleted()
    {
        await using Rig rig = await Rig.Create();
        Fails(rig);
        string id = await Import(rig, "Thing");
        await Failed(rig);

        await rig.Send("owner", new CancelProductImport { SuiteId = rig.SuiteId, ProductId = id });

        Assert.Empty((await Suite(rig)).Imports);
        Assert.DoesNotContain(rig.Worker.Of<CancelImport>(), item => item.ProductId == id);
        rig.Worker.Answers.Remove(typeof(ImportRepository));
        await Import(rig, "Thing");
        await Until(async () => (await Suite(rig)).Imports.Count == 0);
    }

    [Fact]
    public async Task SubmodulesLeftOutAreSaid()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ImportRepository)] = _ => new ImportResult { Submodules = ["vendor/a", "vendor/b"] };

        await Import(rig, "Thing");
        await Until(async () => (await Suite(rig)).Imports.Count == 0);

        Assert.Equal("Imported. Submodules left out: vendor/a, vendor/b", (await Told(rig)).Text);
    }

    [Fact]
    public async Task AnImportIsCancelledByThoseWhoCreateProducts()
    {
        await using Rig rig = await Rig.Create();
        TaskCompletionSource fetching = Hold(rig);
        string id = await Import(rig, "Thing");
        await Until(() => Task.FromResult(rig.Worker.Of<ImportRepository>().Count == 1));
        CancelProductImport cancel = new() { SuiteId = rig.SuiteId, ProductId = id };
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", cancel));

        await rig.Send("owner", cancel);

        Assert.Empty((await Suite(rig)).Imports);
        await Until(() => Task.FromResult(rig.Worker.Of<CancelImport>().Any(item => item.ProductId == id) && rig.Worker.Of<DeleteRepository>().Any(item => item.ProductId == id)));
        fetching.SetResult();
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new GetProduct { ProductId = id }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", cancel));
        Assert.DoesNotContain(rig.Notices.Of("owner"), item => item.Title == "Thing");
    }

    [Fact]
    public async Task RetiringTheSuiteCancelsItsImportsAndKeepsTheFailed()
    {
        await using Rig rig = await Rig.Create();
        Fails(rig);
        await Import(rig, "Broken");
        await Failed(rig);
        rig.Worker.Answers.Remove(typeof(ImportRepository));
        Hold(rig);
        string id = await Import(rig, "Thing");

        await rig.Send("owner", new SetSuiteState { SuiteId = rig.SuiteId, State = LifeState.Retired });

        ProductImport kept = Assert.Single((await Suite(rig)).Imports);
        Assert.Equal("Broken", kept.Name);
        await Until(() => Task.FromResult(rig.Worker.Of<CancelImport>().Any(item => item.ProductId == id)));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RetryProductImport { SuiteId = rig.SuiteId, ProductId = kept.Id, Import = source }));
        await rig.Send("owner", new CancelProductImport { SuiteId = rig.SuiteId, ProductId = kept.Id });
        Assert.Empty((await Suite(rig)).Imports);
    }

    [Fact]
    public async Task ARestartFailsAnImport()
    {
        await using Rig rig = await Rig.Create();
        Hold(rig);
        string id = await Import(rig, "Thing");

        await rig.Restart();
        await rig.Get<IImports>().Recover();
        await rig.Get<IImports>().Recover();

        ProductImport failed = Assert.Single((await Suite(rig)).Imports);
        Assert.Contains("restarted", failed.Problem);
        Assert.Equal(source.Url, failed.Url);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new GetProduct { ProductId = id }));
        Assert.Contains("restarted", (await Told(rig)).Text);
    }

    [Fact]
    public async Task ARestoredBackupFailsTheImportItHeldUnfinished()
    {
        await using Rig rig = await Rig.Create();
        Hold(rig);
        string id = await Import(rig, "Thing");
        string backup = await rig.BackUp();
        RestoreSuiteBackup restore = new() { SuiteId = rig.SuiteId, Backup = backup };
        await Assert.ThrowsAsync<DevException>(() => rig.Admin(restore));
        await rig.Send("owner", new CancelProductImport { SuiteId = rig.SuiteId, ProductId = id });

        await rig.Admin(restore);

        Assert.Contains("backup", Assert.Single((await Suite(rig)).Imports).Problem);

        // One that failed does not hold a restore back.
        await rig.Admin(restore);
    }

    [Theory]
    [InlineData(ProductKind.Maintained, "", 0, 1)]
    [InlineData(ProductKind.Maintained, "2.3", 2, 3)]
    [InlineData(ProductKind.Maintained, " 4.0 ", 4, 0)]
    public async Task AMaintainedProductStartsAtTheVersionGiven(ProductKind kind, string version, int major, int minor)
    {
        await using Rig rig = await Rig.Create();

        string id = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Thing", Kind = kind, StartingVersion = version })).Id;

        LineSummary line = Assert.Single((await rig.Send("owner", new GetProduct { ProductId = id })).Lines);
        Assert.Equal($"{major}.{minor}", line.Name);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("2.3.4")]
    [InlineData("v1.0")]
    public async Task AStartingVersionIsAMajorAndAMinorNumber(string version)
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Thing", Kind = ProductKind.Maintained, StartingVersion = version }));
    }

    [Fact]
    public async Task TheAiIsToldToTrackBinaryFiles()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Add a picture." });

        Assert.Contains("filter=lfs", rig.Job(change).Instructions);
    }

    private static async Task<string> Import(Rig rig, string name, ImportSource? from = null, string user = "owner")
        => (await rig.Send(user, new CreateProduct { SuiteId = rig.SuiteId, Name = name, Kind = ProductKind.Rolling, Import = from ?? source })).Id;

    private static void Fails(Rig rig)
        => rig.Worker.Answers[typeof(ImportRepository)] = _ => throw new DevException("The repository is empty.");

    private static async Task<ProductImport> Failed(Rig rig)
    {
        await Until(async () => (await Suite(rig)).Imports.All(import => import.Problem is not null));
        return Assert.Single((await Suite(rig)).Imports);
    }

    private static TaskCompletionSource Hold(Rig rig)
    {
        TaskCompletionSource held = new();
        rig.Worker.Held[typeof(ImportRepository)] = held.Task;
        return held;
    }

    private static Task<SuiteView> Suite(Rig rig, string user = "owner")
        => rig.Send(user, new GetSuite { SuiteId = rig.SuiteId });

    // It is sent once the change is saved, which the list of imports may be seen ahead of.
    private static async Task<PortalNotice> Told(Rig rig)
    {
        await Until(() => Task.FromResult(rig.Notices.Of("owner").Any(item => item.Title == "Thing")));
        return rig.Notices.Of("owner").Single(item => item.Title == "Thing");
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
