namespace Markwardt.Portal.Dev.Tests;

public sealed class PlacesTests
{
    private readonly string suiteUrl = "suites/tools";

    private readonly string productUrl = "suites/tools/products/editor";

    private readonly string lineUrl = "suites/tools/products/editor/lines/2.0";

    private readonly string changeUrl = "suites/tools/products/editor/changes/4";

    private readonly Mock<IDevApi> api = new();

    private readonly Mock<IAddressBook> addresses = new();

    private readonly Session signedIn = new() { PortalUrl = "https://portal.test/", SignInUrl = "https://portal.test/login", User = new() { Id = "u", Name = "Ada", Email = "ada@example.test" } };

    public PlacesTests()
    {
        Answer<ListSuites, SuiteList>(new() { Suites = [new() { Id = "s", Name = "Tools", Address = suiteUrl, State = LifeState.Active }] });
        Names(suiteUrl, AddressKind.Suite, "s");
        Names(productUrl, AddressKind.Product, "p");
        Names(changeUrl, AddressKind.Change, "c");
    }

    [Fact]
    public async Task TheModuleListsItsPagesBelowThePortal()
    {
        Place place = await Find("computers", signedIn with { CanManageDev = true, Unread = 2 });

        Assert.Equal("Dev", place.Title);
        Assert.Equal([new("Portal", "https://portal.test/") { Icon = "module" }], place.Trail);
        Assert.Equal(place.Trail[0], place.Up);
        Assert.Equal(["Suites", "Notices", "Agents", "Runner", "Settings"], place.Menu.Select(link => link.Text));
        Assert.Equal(2, place.Menu[1].Count);
        Assert.Equal("runner", place.Current);
    }

    [Fact]
    public async Task TheAgentsPageIsOneOfTheModules()
    {
        Place place = await Find("agents", signedIn);

        Assert.Equal("agents", place.Current);
        Assert.Contains(place.Menu, link => link.Url == place.Current);
    }

    [Fact]
    public async Task AVisitorHasNoMenuForTheModule()
    {
        Place place = await Find(string.Empty, signedIn with { User = null });

        Assert.Empty(place.Menu);
    }

    [Fact]
    public async Task ASuiteOffersWhatTheViewerMayUseAndCanBeSearched()
    {
        Answer<GetSuite, SuiteView>(Suite(false, PermissionKeys.Resources));

        Place place = await Find($"{suiteUrl}?tab=resources", signedIn);

        Assert.Equal("Tools", place.Title);
        Assert.Equal("s", place.SuiteId);
        Assert.Equal(["Portal", "Dev"], place.Trail.Select(link => link.Text));
        Assert.Equal(["Overview", "Changes", "Resources"], place.Menu.Select(link => link.Text));
        Assert.Equal($"{suiteUrl}?tab=resources", place.Current);
        Assert.Equal(["Resources"], place.Corner?.Select(link => link.Text));
    }

    [Fact]
    public async Task AChangeSitsBelowItsSuiteProductAndLine()
    {
        Answer<GetChange, ChangeView>(Change([PermissionKeys.SeeFiles]) with { HasFiles = true });

        Place place = await Find($"{changeUrl}?tab=work", signedIn);

        Assert.Equal("#4 Faster start", place.Title);
        Assert.Equal(["./", suiteUrl, productUrl, lineUrl], place.Trail.Skip(1).Select(link => link.Url));
        Assert.Equal(["Portal", "Dev", "Tools", "Editor", "2.0"], place.Trail.Select(link => link.Text));
        Assert.Equal(["Discussion", "Work", "Files"], place.Menu.Select(link => link.Text));
        Assert.Equal($"{changeUrl}?tab=work", place.Current);
        Assert.Equal(("Editor 2.0", lineUrl), (place.Up?.Text, place.Up?.Url));
        Assert.Null(place.SuiteId);
        Assert.Null(place.Corner);
    }

    [Fact]
    public async Task AChangeWithNothingChangedOffersNoFiles()
    {
        Answer<GetChange, ChangeView>(Change([PermissionKeys.SeeFiles]));

        Place place = await Find(changeUrl, signedIn);

        Assert.Equal(["Discussion", "Work"], place.Menu.Select(link => link.Text));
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
        Assert.Equal($"{changeUrl}?tab=files", place.Current);
        Assert.Equal(("Editor 2.0", lineUrl), (place.Up?.Text, place.Up?.Url));
        Assert.Contains(place.Menu, link => link.Url == place.Current);
    }

    [Fact]
    public async Task ASuitePageKeepsItsOverviewAndChangesOutOfItsMenu()
    {
        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.RunAi, PermissionKeys.SuiteSettings));

        Place place = await Find(suiteUrl, signedIn);

        Assert.Equal(["Members", "Agents", "Instructions", "Labels", "Settings"], place.Corner?.Select(link => link.Text));
        Assert.Equal($"{suiteUrl}?tab=agents", place.Corner?.Single(link => link.Text == "Agents").Url);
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
    public async Task ALineShowsItsSectionsItselfAndLeavesDownloadingToItsMenu()
    {
        Answer<GetProduct, ProductView>(Product());
        Answer<GetLine, LineView>(new()
        {
            Line = new() { Id = "l", ProductId = "p", Name = "2.0", Address = lineUrl },
            ProductName = "Editor",
            Kind = ProductKind.Maintained,
            State = LifeState.Active,
            Changes = new() { Open = [], InProgress = [], Ready = [], Complete = [], Unreleased = [] },
            Can = [PermissionKeys.SeeChanges, PermissionKeys.SeeFiles],
        });
        Names(lineUrl, AddressKind.Line, "l");

        Place place = await Find(lineUrl, signedIn);

        Assert.Equal(["Board", "Releases", "Uses", "Files", "Download Zip"], place.Menu.Select(link => link.Text));
        Assert.Equal(["Uses", "Files", "Download Zip"], place.Corner?.Select(link => link.Text));
    }

    [Fact]
    public async Task ARollingProductOffersWhatItsLineDoes()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges, PermissionKeys.SeeFiles, PermissionKeys.Download));

        Place place = await Find(productUrl, signedIn);

        Assert.Equal(["Board", "Releases", "Uses", "Files", "Download Zip", "Cycles", "Release API", "Members", "Settings"], place.Menu.Select(link => link.Text));
        Assert.Equal($"{productUrl}/files", place.Menu.Single(link => link.Text == "Files").Url);
        Assert.Equal(["Uses", "Files", "Cycles", "Release API", "Members", "Settings", "Download Zip"], place.Corner?.Select(link => link.Text));
        Assert.Equal(productUrl, place.Current);
    }

    [Fact]
    public async Task TheListOfARollingProductsChangesIsPartOfItsBoard()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges));

        Place place = await Find($"{productUrl}?tab=changes", signedIn);

        Assert.Equal(productUrl, place.Current);
    }

    [Fact]
    public async Task AMaintainedProductLeavesWhatBelongsToALineToItsLines()
    {
        Answer<GetProduct, ProductView>(Product() with
        {
            Can = [PermissionKeys.SeeChanges, PermissionKeys.SeeFiles],
            Lines = [new() { Id = "l", ProductId = "p", Name = "2.0", Address = lineUrl }],
        });

        Place place = await Find(productUrl, signedIn);

        Assert.Equal(["Overview", "Changes", "Cycles", "Members", "Settings"], place.Menu.Select(link => link.Text));
    }

    [Fact]
    public async Task WhoMayNotSeeChangesStartsOnTheReleasesOfARollingProduct()
    {
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.Download));

        Place place = await Find(productUrl, signedIn with { User = null });

        Assert.Equal(["Releases", "Uses", "Release API"], place.Menu.Select(link => link.Text));
        Assert.Equal($"{productUrl}?tab=releases", place.Current);
    }

    [Fact]
    public async Task AChangeOfARollingProductGoesUpToTheProduct()
    {
        ChangeView change = Change([]);
        Answer<GetChange, ChangeView>(change with { Summary = change.Summary with { LineName = "Editor", LineAddress = productUrl } });

        Place place = await Find(changeUrl, signedIn);

        Assert.Equal(["Portal", "Dev", "Tools", "Editor"], place.Trail.Select(link => link.Text));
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
            IsRemote = true,
            Time = DateTimeOffset.UnixEpoch,
            State = RunState.Succeeded,
            Output = string.Empty,
        });
        Answer<GetProduct, ProductView>(Product());

        Place place = await Find("runs/r", signedIn);

        Assert.Equal("Deploy", place.Title);
        Assert.Equal(["Portal", "Dev", "Tools", "Editor"], place.Trail.Select(link => link.Text));
        Assert.Equal(productUrl, place.Up?.Url);
        Assert.Empty(place.Menu);
    }

    [Fact]
    public async Task TheProductOfASingleProductSuiteOffersWhatTheSuiteDoesAndLeavesItsLevelOut()
    {
        Answer<ListSuites, SuiteList>(new() { Suites = [new() { Id = "s", Name = "Tools", Address = suiteUrl, State = LifeState.Active, IsSingle = true }] });
        Answer<GetProduct, ProductView>(Rolling(PermissionKeys.SeeChanges) with { IsSingle = true });
        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.RunAi, PermissionKeys.Resources, PermissionKeys.SuiteSettings) with { IsSingle = true });

        Place place = await Find(productUrl, signedIn);

        Assert.Equal(["Portal", "Dev"], place.Trail.Select(link => link.Text));
        Assert.Equal(["Board", "Releases", "Cycles", "Members", "Agents", "Instructions", "Labels", "Resources", "Settings"], place.Menu.Select(link => link.Text));
        Assert.Equal(["Cycles", "Members", "Agents", "Instructions", "Labels", "Resources", "Settings"], place.Corner?.Select(link => link.Text));
        Assert.Equal("s", place.SuiteId);
        Assert.Equal("s", place.HelpSuiteId);
    }

    [Fact]
    public async Task ASingleProductSuiteWithoutItsProductYetOffersNothingElse()
    {
        Answer<GetSuite, SuiteView>(Suite(true, PermissionKeys.SuiteSettings) with { IsSingle = true });

        Place place = await Find(suiteUrl, signedIn);

        Assert.Equal(["Overview"], place.Menu.Select(link => link.Text));
    }

    [Fact]
    public async Task WhatCannotBeReadLeavesTheModule()
    {
        api.Setup(server => server.Send(It.IsAny<GetProduct>(), It.IsAny<CancellationToken>())).ThrowsAsync(new DevError("No such product."));

        Place place = await Find(productUrl, signedIn);

        Assert.Equal("Dev", place.Title);
        Assert.Null(place.Current);
        Assert.NotEmpty(place.Menu);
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
        => new() { Id = "p", SuiteId = "s", Name = "Editor", Address = productUrl, UrlId = "editor", Kind = ProductKind.Maintained, State = LifeState.Active, ApiUrl = string.Empty };

    private ProductView Rolling(params string[] can)
        => Product() with { Kind = ProductKind.Rolling, Can = [.. can], Lines = [new() { Id = "l", ProductId = "p", Name = "Editor", Address = productUrl }] };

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
