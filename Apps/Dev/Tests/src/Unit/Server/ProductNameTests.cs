namespace Markwardt.Portal.Dev.Tests;

/// <summary>Renaming products, and the folder names they keep.</summary>
public sealed class ProductNameTests
{
    [Fact]
    public async Task OwnersRenameAProductAndNothingElseOfItChanges()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        ProductView before = await Product(rig, rig.ProductId);
        await Assert.ThrowsAsync<DevException>(() => Rename(rig, rig.ProductId, "Editor", "manager"));

        await Rename(rig, rig.ProductId, " Editor: Pro/2 ");

        ProductView after = await Product(rig, rig.ProductId);
        Assert.Equal("Editor: Pro/2", after.Name);
        Assert.Equal((before.Address, before.UrlId, "App"), (after.Address, after.UrlId, after.Folder));
        Assert.Equal("Editor: Pro/2", (await rig.Change(change)).Summary.ProductName);
    }

    [Fact]
    public async Task ANameIsUniqueInItsSuiteAndAsLongAsASuites()
    {
        await using Rig rig = await Rig.Create();
        string other = await Add(rig, "Library");

        await Assert.ThrowsAsync<DevException>(() => Rename(rig, other, "app"));
        await Assert.ThrowsAsync<DevException>(() => Rename(rig, other, " "));
        await Assert.ThrowsAsync<DevException>(() => Rename(rig, other, new string('a', 81)));
        await Assert.ThrowsAsync<DevException>(() => Add(rig, "APP"));

        await Rename(rig, other, "LIBRARY");
        await Rename(rig, other, new string('a', 80));
    }

    [Theory]
    [InlineData("My Tool 2.0", "My Tool 2.0")]
    [InlineData("  .hidden/../thing ", "hidden..thing")]
    [InlineData("C#: Editor?", "C Editor")]
    [InlineData("Café", "Café")]
    [InlineData("???", "product")]
    [InlineData("Ends. ", "Ends")]
    [InlineData("con", "con-2")]
    [InlineData("0123456789012345678901234567890123456789extra", "0123456789012345678901234567890123456789")]
    public async Task AFolderNameIsMadeFromTheFirstName(string name, string folder)
    {
        await using Rig rig = await Rig.Create();

        string id = await Add(rig, name);

        Assert.Equal(folder, (await Product(rig, id)).Folder);
    }

    [Fact]
    public async Task AClashOfFolderNamesGetsANumber()
    {
        await using Rig rig = await Rig.Create();
        await Rename(rig, rig.ProductId, "Editor");

        string again = await Add(rig, "app");
        await Rename(rig, again, "Third");
        string once = await Add(rig, "App?");

        Assert.Equal("app-2", (await Product(rig, again)).Folder);
        Assert.Equal("App-3", (await Product(rig, once)).Folder);
    }

    [Fact]
    public async Task AProductFromBeforeKeepsItsFolder()
    {
        await using Rig rig = await Rig.Create();
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Products.Find(rig.ProductId)!.Folder = "");

        await Rename(rig, rig.ProductId, "Editor");
        await rig.Restart();

        Assert.Equal("App", (await Product(rig, rig.ProductId)).Folder);
    }

    [Fact]
    public async Task TheFolderIsToldOnlyToThoseWhoSeeTheFiles()
    {
        await using Rig rig = await Rig.Create();

        Assert.Equal("App", (await rig.Send("developer", new GetProduct { ProductId = rig.ProductId })).Folder);
        Assert.Null((await rig.Send("reporter", new GetProduct { ProductId = rig.ProductId })).Folder);
    }

    [Fact]
    public async Task WorkRunsInTheFolderAndTheAiIsToldOfItAndTheScriptVariables()
    {
        await using Rig rig = await Rig.Create();
        await Rename(rig, rig.ProductId, "Editor");
        string change = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Do it." });

        RigJob job = rig.Job(change);
        Assert.Equal("App", job.Handed.ProductFolder);
        Assert.Contains("the product Editor, in the folder `App`", job.Instructions);
        Assert.Contains("DEV_OUTPUT", job.Instructions);
        Assert.Contains("DEV_VERSION", job.Instructions);
        Assert.Contains("safe to run again", job.Instructions);
    }

    private static Task<ProductView> Product(Rig rig, string id)
        => rig.Send("owner", new GetProduct { ProductId = id });

    private static async Task<string> Add(Rig rig, string name)
        => (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = name, Kind = ProductKind.Rolling })).Id;

    private static Task<Done> Rename(Rig rig, string id, string name, string user = "owner")
        => rig.Send(user, new SetProductName { ProductId = id, Name = name });
}
