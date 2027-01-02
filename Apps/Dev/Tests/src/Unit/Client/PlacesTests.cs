namespace Markwardt.Portal.Dev.Tests;

public sealed class PlacesTests
{
    private readonly string suiteUrl = "tools";

    private readonly string productUrl = "tools/editor";

    private readonly string lineUrl = "tools/editor/lines/2.0";

    private readonly string changeUrl = "tools/editor/changes/4";

    private readonly Mock<IDevApi> api = new();

    private readonly Mock<IAddressBook> addresses = new();

    private readonly Session signedIn = new() { User = new() { Id = "u", Name = "Ada" } };

    public PlacesTests()
    {
        Answer<ListSuites, SuiteList>(new() { Suites = [new() { Id = "s", Name = "Tools", Address = suiteUrl, State = LifeState.Active }] });
        Names(suiteUrl, AddressKind.Suite, "s");
        Names(productUrl, AddressKind.Product, "p");
        Names(changeUrl, AddressKind.Change, "c");
    }

    [Theory]
    [InlineData("")]
    [InlineData("_/agents")]
    [InlineData("?tab=notices")]
    public async Task APageOutsideEverySuiteHasNothingAboveItOrInItsMenu(string address)
    {
        Place place = await Find(address, signedIn);

        Assert.Equal("Dev", place.Title);
        Assert.Empty(place.Trail);
        Assert.Null(place.Up);
        Assert.Empty(place.Menu);
        Assert.Null(place.HelpSuiteId);
    }

    [Fact]
    public async Task ASuiteOffersWhatTheViewerMayUseAndCanBeSearched()
    {
        Answer<GetSuite, SuiteView>(Suite(false, PermissionKeys.Resources));

        Place place = await Find($"{suiteUrl}?tab=resources", signedIn);

        Assert.Equal("Tools", place.Title);
        Assert.Equal("s", place.SuiteId);
        Assert.Equal([new("Suites", "./") { Icon = "suite" }], place.Trail);
        Assert.Equal(["Resources"], place.Menu.Select(link => link.Text));
    }

    [Fact]
    public async Task AChangeSitsBelowItsSuiteProductAndLine()
    {
        Answer<GetChange, ChangeView>(Change([PermissionKeys.SeeFiles]) with { HasFiles = true });

        Place place = await Find($"{changeUrl}?tab=work", signedIn);

        Assert.Equal("#4 Faster start", place.Title);
        Assert.Equal(["./", suiteUrl, productUrl, lineUrl], place.Trail.Select(link => link.Url));
        Assert.Equal(["Suites", "Tools", "Editor", "2.0"], place.Trail.Select(link => link.Text));
        Assert.Empty(place.Menu);
        Assert.Equal(("Editor 2.0", lineUrl), (place.Up?.Text, place.Up?.Url));
        Assert.Null(place.SuiteId);
    }

    [Fact]
    public async Task AChangeWithoutALineGoesUpToItsProduct()
    {
        ChangeView change = Change([]);
        Answer<GetChange, ChangeView>(change with { Summary = change.Summary with { LineId = null, LineName = null, LineAddress = null } });

        Place place = await Find(changeUrl, signedIn);

        Assert.Equal(productUrl, place.Up?.Url);
    }

    [Fact]
    public async Task TheFilesOfAChangeAreShownAsPartOfIt()
    {
        Answer<GetChange, ChangeView>(Change([PermissionKeys.SeeFiles]) with { HasFiles = true });
        Names($"{changeUrl}/files", AddressKind.Change, "c", true);

        Place place = await Find($"{changeUrl}/files?path=src&file=src%2Fa.cs", signedIn);

        Assert.Equal("#4 Faster start", place.Title);
        Assert.Equal(("Editor 2.0", lineUrl), (place.Up?.Text, place.Up?.Url));
    }

    [Fact]
    public async Task ASuitesMenuHoldsWhatItsPageDoesNotShow()
    {
        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.RunAi, PermissionKeys.SuiteSettings));

        Place place = await Find(suiteUrl, signedIn);

        Assert.Equal(["Members", "Agents", "Instructions", "Labels", "Settings"], place.Menu.Select(link => link.Text));
        Assert.Equal($"{suiteUrl}?tab=agents", place.Menu.Single(link => link.Text == "Agents").Url);
    }

    [Theory]
    [InlineData("run-ai", true)]
    [InlineData("develop", true)]
    [InlineData("add-agents", true)]
    [InlineData("manage-agents", true)]
    [InlineData("report", false)]
    public async Task ASuitesAgentsAreForWhoMayUseOrManageThem(string permission, bool offered)
    {
        Answer<GetSuite, SuiteView>(Suite(true, permission));

        Place place = await Find(suiteUrl, signedIn);

        Assert.Equal(offered, place.Menu.Any(link => link.Text == "Agents"));
    }

    [Fact]
    public async Task JournalsAreForDevelopers()
    {
        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.Develop));
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.Develop));
        Assert.Equal($"{suiteUrl}?tab=journal", (await Find(suiteUrl, signedIn)).Menu.Single(link => link.Text == "Journal").Url);
        Assert.Equal($"{productUrl}?tab=journal", (await Find(productUrl, signedIn)).Menu.Single(link => link.Text == "Journal").Url);

        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.Report));
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.Report));
        Assert.DoesNotContain((await Find(suiteUrl, signedIn)).Menu, link => link.Text == "Journal");
        Assert.DoesNotContain((await Find(productUrl, signedIn)).Menu, link => link.Text == "Journal");
    }

    [Fact]
    public async Task ALinesMenuHoldsItsUsesFilesAndDownload()
    {
        Answer<GetProduct, ProductView>(Product());
        Answer<GetLine, LineView>(new()
        {
            Line = new() { Id = "l", ProductId = "p", Name = "2.0", Address = lineUrl, FilesAddress = $"{lineUrl}/files" },
            ProductName = "Editor",
            Kind = ProductKind.Maintained,
            State = LifeState.Active,
            Changes = new() { Open = [], InProgress = [], Ready = [], Complete = [], Unreleased = [] },
            Can = [PermissionKeys.SeeChanges, PermissionKeys.SeeFiles],
        });
        Names(lineUrl, AddressKind.Line, "l");

        Place place = await Find(lineUrl, signedIn);

        Assert.Equal(["Uses", "Files", "Download Zip"], place.Menu.Select(link => link.Text));
        Assert.Equal(["Suites", "Tools", "Editor"], place.Trail.Select(link => link.Text));
    }

    [Fact]
    public async Task SideChatsAreInTheMenuOfALineForThoseWhoRunWork()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.RunAi));
        Assert.Equal($"{productUrl}?tab=chats", (await Find(productUrl, signedIn)).Menu.Single(link => link.Text == "Side Chats").Url);

        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.Report));
        Assert.DoesNotContain((await Find(productUrl, signedIn)).Menu, link => link.Text == "Side Chats");

        Answer<GetProduct, ProductView>(Product() with { Can = [PermissionKeys.SeeChanges, PermissionKeys.RunAi] });
        Assert.DoesNotContain((await Find(productUrl, signedIn)).Menu, link => link.Text == "Side Chats");
    }

    [Fact]
    public async Task AMissionSitsBelowItsLine()
    {
        string url = $"{productUrl}/missions/3";
        Answer<GetProduct, ProductView>(Product());
        Answer<GetCycle, CycleView>(new()
        {
            Summary = new()
            {
                Id = "c",
                Address = url,
                SuiteId = "s",
                ProductId = "p",
                ProductName = "Editor",
                ProductAddress = productUrl,
                LineId = "l",
                LineName = "2.0",
                LineAddress = lineUrl,
                Name = "Tidy",
                State = CycleState.Running,
                Counts = new(),
            },
            Info = new() { Id = "c", ProductId = "p", LineId = "l", Name = "Tidy" },
        });
        Names(url, AddressKind.Cycle, "c");

        Place place = await Find(url, signedIn);

        Assert.Equal(("Tidy", lineUrl), (place.Title, place.Up?.Url));
        Assert.Equal(["Suites", "Tools", "Editor", "2.0"], place.Trail.Select(link => link.Text));
    }

    [Fact]
    public async Task ARollingProductOffersWhatItsLineDoes()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.Report, PermissionKeys.SeeFiles, PermissionKeys.Download));

        Place place = await Find(productUrl, signedIn);

        Assert.Equal(["Uses", "Files", "Release API", "Front Page", "Members", "Settings", "Download Zip"], place.Menu.Select(link => link.Text));
        Assert.Equal($"{productUrl}/files", place.Menu.Single(link => link.Text == "Files").Url);
    }

    [Fact]
    public async Task AReporterWhoIsNotAMemberIsOfferedNoMembers()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.Report) with { IsMember = false });

        Place place = await Find(productUrl, signedIn);

        Assert.DoesNotContain("Members", place.Menu.Select(link => link.Text));
    }

    [Fact]
    public async Task AMaintainedProductLeavesWhatBelongsToALineToItsLines()
    {
        Answer<GetProduct, ProductView>(Product() with
        {
            Can = [PermissionKeys.SeeChanges, PermissionKeys.Report, PermissionKeys.SeeFiles],
            Lines = [new() { Id = "l", ProductId = "p", Name = "2.0", Address = lineUrl, FilesAddress = $"{lineUrl}/files" }],
        });

        Place place = await Find(productUrl, signedIn);

        Assert.Equal(["Front Page", "Members", "Settings"], place.Menu.Select(link => link.Text));
        Assert.Equal($"{productUrl}.git", place.Menu[0].Url);
    }

    [Fact]
    public async Task AVisitorIsOfferedNoSettingsOfAProduct()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.Download));

        Place place = await Find(productUrl, signedIn with { User = null });

        Assert.Equal(["Uses", "Release API", "Front Page"], place.Menu.Select(link => link.Text));
    }

    [Fact]
    public async Task WhoOnlyReadsChangesWithTheSourceIsOfferedNoWorkOrSettings()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.SeeFiles) with { IsMember = false });

        Place place = await Find(productUrl, signedIn);

        Assert.Equal(["Uses", "Files", "Front Page", "Download Zip"], place.Menu.Select(link => link.Text));
    }

    [Fact]
    public async Task AReleaseOffersItsFilesAndDownloadInItsMenu()
    {
        Answer<GetRelease, ReleaseView>(new()
        {
            Summary = new() { Id = "v", ProductId = "p", LineId = "l", Version = "2.0.1", Address = $"{productUrl}/releases/2.0.1", State = RunState.Succeeded, Time = DateTimeOffset.UnixEpoch },
            ProductName = "Editor",
            Notes = string.Empty,
            Highlights = string.Empty,
            Output = string.Empty,
            Can = [PermissionKeys.SeeFiles],
        });
        Answer<GetProduct, ProductView>(Product() with { Lines = [new() { Id = "l", ProductId = "p", Name = "2.0", Address = lineUrl, FilesAddress = $"{lineUrl}/files" }] });
        Names($"{productUrl}/releases/2.0.1", AddressKind.Release, "v");

        Place place = await Find($"{productUrl}/releases/2.0.1", signedIn);

        Assert.Equal(["Files", "Download Zip"], place.Menu.Select(link => link.Text));
        Assert.Equal(["Suites", "Tools", "Editor", "2.0"], place.Trail.Select(link => link.Text));
        Assert.Equal(("Editor 2.0", lineUrl), (place.Up?.Text, place.Up?.Url));
    }

    [Fact]
    public async Task AChangeOfARollingProductGoesUpToTheProduct()
    {
        ChangeView change = Change([]);
        Answer<GetChange, ChangeView>(change with { Summary = change.Summary with { LineName = "Editor", LineAddress = productUrl } });

        Place place = await Find(changeUrl, signedIn);

        Assert.Equal(["Suites", "Tools", "Editor"], place.Trail.Select(link => link.Text));
        Assert.Equal(productUrl, place.Up?.Url);
    }

    [Fact]
    public async Task ARunSitsBelowTheProductWhoseActionItIs()
    {
        Answer<GetRun, RunInfo>(new()
        {
            Id = "r",
            ProductId = "p",
            ActionName = "Deploy",
            User = new() { Id = "u", Name = "Ada" },
            Target = "main",
            Time = DateTimeOffset.UnixEpoch,
            State = RunState.Succeeded,
            Output = string.Empty,
        });
        Answer<GetProduct, ProductView>(Product());

        Place place = await Find("_/runs/r", signedIn);

        Assert.Equal("Deploy", place.Title);
        Assert.Equal(["Suites", "Tools", "Editor"], place.Trail.Select(link => link.Text));
        Assert.Equal(productUrl, place.Up?.Url);
        Assert.Empty(place.Menu);
    }

    [Fact]
    public async Task TheProductOfASingleProductSuiteOffersWhatTheSuiteDoesAndLeavesItsLevelOut()
    {
        Answer<ListSuites, SuiteList>(new() { Suites = [new() { Id = "s", Name = "Tools", Address = suiteUrl, State = LifeState.Active, IsSingle = true }] });
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.Report) with { IsSingle = true });
        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.RunAi, PermissionKeys.Resources, PermissionKeys.SuiteSettings) with { IsSingle = true });

        Place place = await Find(productUrl, signedIn);

        Assert.Equal(["Suites"], place.Trail.Select(link => link.Text));
        Assert.Equal(["Front Page", "Members", "Agents", "Instructions", "Labels", "Resources", "Settings"], place.Menu.Select(link => link.Text));
        Assert.Equal("s", place.SuiteId);
        Assert.Equal("s", place.HelpSuiteId);
    }

    [Fact]
    public async Task ASingleProductSuiteWithoutItsProductYetOffersNothingElse()
    {
        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.SuiteSettings) with { IsSingle = true });

        Place place = await Find(suiteUrl, signedIn);

        Assert.Empty(place.Menu);
    }

    [Fact]
    public async Task WhatCannotBeReadLeavesAPlaceOutsideEverySuite()
    {
        api.Setup(server => server.Send(It.IsAny<GetProduct>(), It.IsAny<CancellationToken>())).ThrowsAsync(new DevError("No such product."));

        Place place = await Find(productUrl, signedIn);

        Assert.Equal("Dev", place.Title);
        Assert.Empty(place.Trail);
    }

    private Task<Place> Find(string address, Session session)
        => new Places(api.Object, addresses.Object).Find(address, session);

    private void Names(string path, AddressKind kind, string id, bool isFiles = false)
        => addresses.Setup(book => book.Find(path, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResolvedAddress { Kind = kind, Id = id, SuiteId = "s", Path = path, IsFiles = isFiles });

    private void Answer<TRequest, TResponse>(TResponse response)
        where TRequest : IRequest<TResponse>
        => api.Setup(server => server.Send(It.Is<IRequest<TResponse>>(request => request is TRequest), It.IsAny<CancellationToken>())).ReturnsAsync(response);

    private SuiteView Suite(bool member, params string[] can)
        => new() { Id = "s", Name = "Tools", Address = suiteUrl, UrlId = "tools", State = LifeState.Active, IsMember = member, Can = [.. can] };

    private ProductView Product()
        => new() { Id = "p", SuiteId = "s", Name = "Editor", Address = productUrl, UrlId = "editor", Kind = ProductKind.Maintained, State = LifeState.Active, IsMember = true, ApiUrl = string.Empty };

    private ProductView Rolling(params string[] can)
        => Product() with { Kind = ProductKind.Rolling, Can = [.. can], Lines = [new() { Id = "l", ProductId = "p", Name = "Editor", Address = productUrl, FilesAddress = $"{productUrl}/files" }] };

    private ChangeView Change(IReadOnlyList<string> can)
        => new()
        {
            Summary = new()
            {
                Id = "c",
                Number = 4,
                Address = changeUrl,
                ProductAddress = productUrl,
                LineAddress = lineUrl,
                SuiteId = "s",
                ProductId = "p",
                ProductName = "Editor",
                LineId = "l",
                LineName = "2.0",
                Title = "Faster start",
                State = ChangeState.Open,
                Reporter = new() { Id = "u", Name = "Ada" },
                Updated = DateTimeOffset.UnixEpoch,
            },
            Can = [.. can],
        };
}
