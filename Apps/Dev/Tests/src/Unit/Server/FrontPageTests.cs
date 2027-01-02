namespace Markwardt.Portal.Dev.Tests;

/// <summary>What a product's git address shows in a browser, and single files downloaded.</summary>
public sealed class FrontPageTests
{
    [Fact]
    public async Task AGitAddressResolvesToItsReadableOne()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetSuiteUrlId { SuiteId = rig.SuiteId, UrlId = "orchard" });
        await rig.Send("owner", new SetProductUrlId { ProductId = rig.ProductId, UrlId = "harvest" });

        foreach (string path in (string[])["orchard/harvest.git", $"{rig.SuiteId}/{rig.ProductId}.git"])
        {
            ResolvedAddress found = await rig.Send("developer", new ResolveAddress { Path = path });

            Assert.Equal((AddressKind.Git, rig.ProductId, "orchard/harvest.git"), (found.Kind, found.Id, found.Path));
        }

        // A suite's git address is that of the product with its URL ID, of which there is none here.
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new ResolveAddress { Path = "orchard.git" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new ResolveAddress { Path = "orchard/harvest.git" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send(null, new ResolveAddress { Path = "orchard/harvest.git" }));
    }

    [Fact]
    public async Task ItShowsTheLinesNotRetiredNewestFirstWithTheirReleases()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string kept = await Release(rig);
        string next = (await rig.Send("owner", new CreateLine { ProductId = rig.ProductId })).Id;

        FrontView front = await rig.Send("developer", new GetFront { ProductId = rig.ProductId });

        Assert.True(front is { HasSource: true, NeedsToken: true, IsRetired: false });
        Assert.EndsWith(".git", front.CloneUrl, StringComparison.Ordinal);
        Assert.Equal([next, rig.LineId], front.Lines.Select(line => line.Id));
        Assert.Equal([kept], front.Lines[1].Releases.Select(release => release.Id));

        await rig.Send("manager", new SetReleaseState { ReleaseId = kept, Retired = true });
        await rig.Send("owner", new SetLineState { LineId = next, State = LifeState.Retired });
        front = await rig.Send("developer", new GetFront { ProductId = rig.ProductId });

        Assert.Equal([rig.LineId], front.Lines.Select(line => line.Id));
        Assert.Empty(front.Lines[0].Releases);
    }

    [Fact]
    public async Task WhoDoesNotSeeTheSourceIsShownNothingToCloneItWith()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        string release = await Release(rig);

        FrontView front = await rig.Send("reporter", new GetFront { ProductId = rig.ProductId });

        Assert.True(front is { HasSource: false, CloneUrl: null, NeedsToken: false });
        Assert.Equal([release], Assert.Single(front.Lines).Releases.Select(item => item.Id));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", new GetFront { ProductId = rig.ProductId }));
    }

    [Fact]
    public async Task OneFileIsDownloadedAsItIs()
    {
        await using Rig rig = await Rig.Create(listen: true);
        rig.Worker.Contents["src/a b.bin"] = [1, 2, 3];
        using HttpClient client = new() { BaseAddress = new(rig.App.Urls.First() + "/") };
        client.DefaultRequestHeaders.Add("X-Test-User", "developer");
        string address = $"{DevRoutes.File}?product={rig.ProductId}&line={rig.LineId}&path=";

        using HttpResponseMessage response = await client.GetAsync(address + Uri.EscapeDataString("src/a b.bin"));
        using HttpResponseMessage outside = await client.GetAsync(address + Uri.EscapeDataString("../secret"));

        Assert.Equal([1, 2, 3], await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("a b.bin", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.False(outside.IsSuccessStatusCode);
        Assert.Equal("src/a b.bin", Assert.Single(rig.Worker.Of<ReadTreeFile>()).Path);
    }

    private async Task<string> Release(Rig rig)
    {
        string id = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId })).Id;
        await rig.Ran();
        return id;
    }
}
