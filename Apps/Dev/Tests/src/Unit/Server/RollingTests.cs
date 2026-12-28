namespace Markwardt.Portal.Dev.Tests;

public sealed class RollingTests
{
    [Fact]
    public async Task AChangeOfARollingProductIsAlwaysOnItsLine()
    {
        await using Rig rig = await Rig.Create(ProductKind.Rolling);

        string change = (await rig.Send("reporter", new ReportChange { ProductId = rig.ProductId, Text = "Broken." })).Id;
        string reported = (await rig.Change(change)).Summary.LineId!;
        await rig.Send("developer", new SetLine { ChangeId = change, LineId = null });

        Assert.Equal((rig.LineId, rig.LineId), (reported, (await rig.Change(change)).Summary.LineId));
    }

    [Fact]
    public async Task AChangeOfAMaintainedProductMayStillWaitForALine()
    {
        await using Rig rig = await Rig.Create();

        string change = (await rig.Send("reporter", new ReportChange { ProductId = rig.ProductId, Text = "Broken." })).Id;

        Assert.Null((await rig.Change(change)).Summary.LineId);
    }

    [Fact]
    public async Task ChangesSavedWithoutALineAreGivenTheOnlyOne()
    {
        await using Rig rig = await Rig.Create(ProductKind.Rolling);
        string change = await rig.Report();
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.LineId = null);

        await rig.Restart();

        Assert.Equal(rig.LineId, (await rig.Change(change)).Summary.LineId);
    }

    [Fact]
    public async Task ARollingLineHasTheAddressOfItsProduct()
    {
        await using Rig rig = await Rig.Create(ProductKind.Rolling);
        ProductView product = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId });

        Assert.Equal(product.Address, Assert.Single(product.Lines).Address);
        foreach (string path in (string[])[$"lines/{rig.LineId}", $"{product.Address}/lines/main"])
        {
            ResolvedAddress found = await rig.Send("owner", new ResolveAddress { Path = path });
            Assert.Equal((AddressKind.Product, rig.ProductId, product.Address), (found.Kind, found.Id, found.Path));
        }

        foreach (string path in (string[])[$"{product.Address}/files", $"{product.Address}/lines/main/files", $"lines/{rig.LineId}/files"])
        {
            ResolvedAddress found = await rig.Send("owner", new ResolveAddress { Path = path });
            Assert.Equal((AddressKind.Line, rig.LineId, true, $"{product.Address}/files"), (found.Kind, found.Id, found.IsFiles, found.Path));
        }
    }

    [Fact]
    public async Task AMaintainedProductHasNoFilesOfItsOwn()
    {
        await using Rig rig = await Rig.Create();
        ProductView product = await rig.Send("owner", new GetProduct { ProductId = rig.ProductId });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ResolveAddress { Path = $"{product.Address}/files" }));
    }

    [Theory]
    [InlineData(ProductKind.Rolling, false, "Manage Uses")]
    [InlineData(ProductKind.Maintained, true, "Manage Lines")]
    public async Task APermissionTableOffersWhatItsKindOfProductHas(ProductKind kind, bool replicates, string lines)
    {
        await using Rig rig = await Rig.Create(kind);

        PermissionTable table = await rig.Send("owner", new GetTable { SuiteId = rig.SuiteId, ProductId = rig.ProductId });

        Assert.Equal(replicates, table.Rows.Any(row => row.Key == PermissionKeys.Replicate));
        Assert.Equal(lines, table.Rows.Single(row => row.Key == PermissionKeys.ManageLines).Name);
    }

    [Fact]
    public async Task SearchFindsARollingProductOnce()
    {
        await using Rig rig = await Rig.Create(ProductKind.Rolling);

        SearchResult result = Assert.Single((await rig.Send("owner", new Search { SuiteId = rig.SuiteId, Text = "App" })).Results);

        Assert.Equal(("product", "App"), (result.Kind, result.Title));
    }

    [Fact]
    public async Task WhatHasToBeReleasedFirstIsNamedOnce()
    {
        await using Rig rig = await Rig.Create();
        string library = (await rig.Send("owner", new CreateProduct { SuiteId = rig.SuiteId, Name = "Lib", Kind = ProductKind.Rolling })).Id;
        string used = (await rig.Send("owner", new GetProduct { ProductId = library })).Lines[0].Id;
        await rig.Send("manager", new SetLineUses { LineId = rig.LineId, UsedLineIds = [used] });

        ReleasePreview preview = await rig.Send("manager", new PreviewRelease { LineId = rig.LineId });

        Assert.Equal("Release Lib first.", preview.Blocked);
    }
}
