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
        Notification told = (await Told(rig)).Single(item => item.Title == "Thing: imported");
        Assert.Equal($"products/{id}", told.Url);
        await rig.Store.Run(() => Assert.DoesNotContain("secret", System.Text.Json.JsonSerializer.Serialize(rig.Store.Global.Outbox.Select(item => item.Json))));
    }

    [Fact]
    public async Task AFailedImportLeavesNoProductAndSaysWhy()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ImportRepository)] = _ => throw new DevException("The repository is empty.");

        string id = await Import(rig, "Thing");
        await Until(async () => (await Suite(rig)).Imports.Count == 0);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new GetProduct { ProductId = id }));
        Assert.Equal("The repository is empty.", (await Told(rig)).Single(item => item.Title == "Thing: the import failed").Text);
        await Until(() => Task.FromResult(rig.Worker.Of<DeleteRepository>().Any(item => item.ProductId == id)));

        // Its name is free again.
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

        Assert.Equal("Submodules left out: vendor/a, vendor/b", (await Told(rig)).Single(item => item.Title == "Thing: imported").Text);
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
        Assert.DoesNotContain(await Told(rig), item => item.Title.StartsWith("Thing", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RetiringTheSuiteCancelsItsImports()
    {
        await using Rig rig = await Rig.Create();
        Hold(rig);
        string id = await Import(rig, "Thing");

        await rig.Send("owner", new SetSuiteState { SuiteId = rig.SuiteId, State = LifeState.Retired });

        Assert.Empty((await Suite(rig)).Imports);
        await Until(() => Task.FromResult(rig.Worker.Of<CancelImport>().Any(item => item.ProductId == id)));
    }

    [Fact]
    public async Task ARestartEndsAnImport()
    {
        await using Rig rig = await Rig.Create();
        Hold(rig);
        string id = await Import(rig, "Thing");

        await rig.Restart();
        await rig.Get<IImports>().Recover();

        Assert.Empty((await Suite(rig)).Imports);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new GetProduct { ProductId = id }));
        Assert.Contains("restarted", (await Told(rig)).Single(item => item.Title == "Thing: the import failed").Text);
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

    private static async Task<string> Import(Rig rig, string name, ImportSource? from = null)
        => (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = name, Kind = ProductKind.Rolling, Import = from ?? source })).Id;

    private static TaskCompletionSource Hold(Rig rig)
    {
        TaskCompletionSource held = new();
        rig.Worker.Held[typeof(ImportRepository)] = held.Task;
        return held;
    }

    private static Task<SuiteView> Suite(Rig rig, string user = "owner")
        => rig.Send(user, new GetSuite { SuiteId = rig.SuiteId });

    private static async Task<IReadOnlyList<Notification>> Told(Rig rig)
        => (await rig.Send("owner", new GetNotifications())).Notifications;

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
