namespace Markwardt.Portal.Dev.Tests;

public sealed class PlacesTests
{
    private readonly Mock<IDevApi> api = new();

    private readonly Session signedIn = new() { PortalUrl = "https://portal.test/", SignInUrl = "https://portal.test/login", User = new() { Id = "u", Name = "Ada", Email = "ada@example.test" } };

    public PlacesTests()
    {
        Answer<ListSuites, SuiteList>(new() { Suites = [new() { Id = "s", Name = "Tools", State = LifeState.Active }] });
    }

    [Fact]
    public async Task TheModuleListsItsPagesBelowThePortal()
    {
        Place place = await Find("computers", signedIn with { CanManageDev = true, Unread = 2 });

        Assert.Equal("Dev", place.Title);
        Assert.Equal([new("Portal", "https://portal.test/") { Icon = "module" }], place.Trail);
        Assert.Equal(place.Trail[0], place.Up);
        Assert.Equal(["Suites", "Notices", "Computers", "Settings"], place.Menu.Select(link => link.Text));
        Assert.Equal(2, place.Menu[1].Count);
        Assert.Equal("computers", place.Current);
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

        Place place = await Find("suites/s?tab=resources", signedIn);

        Assert.Equal("Tools", place.Title);
        Assert.Equal("s", place.SuiteId);
        Assert.Equal(["Portal", "Dev"], place.Trail.Select(link => link.Text));
        Assert.Equal(["Overview", "Changes", "Resources"], place.Menu.Select(link => link.Text));
        Assert.Equal("suites/s?tab=resources", place.Current);
    }

    [Fact]
    public async Task AChangeSitsBelowItsSuiteProductAndLine()
    {
        Answer<GetChange, ChangeView>(Change([PermissionKeys.SeeFiles]));

        Place place = await Find("changes/c?tab=work", signedIn);

        Assert.Equal("#4 Faster start", place.Title);
        Assert.Equal(["./", "suites/s", "products/p", "lines/l"], place.Trail.Skip(1).Select(link => link.Url));
        Assert.Equal(["Portal", "Dev", "Tools", "Editor", "2.0"], place.Trail.Select(link => link.Text));
        Assert.Equal(["Discussion", "AI work", "Files", "Download zip"], place.Menu.Select(link => link.Text));
        Assert.True(place.Menu[^1].Download);
        Assert.Equal("changes/c?tab=work", place.Current);
        Assert.Equal(("Editor 2.0", "lines/l"), (place.Up?.Text, place.Up?.Url));
        Assert.Null(place.SuiteId);
    }

    [Fact]
    public async Task AChangeWithoutALineGoesUpToItsProduct()
    {
        ChangeView change = Change([]);
        Answer<GetChange, ChangeView>(change with { Summary = change.Summary with { LineId = null, LineName = null } });

        Place place = await Find("changes/c", signedIn);

        Assert.Equal("products/p", place.Up?.Url);
    }

    [Fact]
    public async Task TheFilesOfAChangeAreShownAsPartOfIt()
    {
        Answer<GetChange, ChangeView>(Change([PermissionKeys.SeeFiles]));

        Place place = await Find("files?product=p&change=c&path=src&file=src%2Fa.cs", signedIn);

        Assert.Equal("#4 Faster start", place.Title);
        Assert.Equal("files?product=p&change=c", place.Current);
        Assert.Equal(("#4 Faster start", "changes/c"), (place.Up?.Text, place.Up?.Url));
        Assert.Contains(place.Menu, link => link.Url == place.Current);
    }

    [Fact]
    public async Task ARunSitsBelowTheProductWhoseActionItIs()
    {
        Answer<GetRun, RunInfo>(new()
        {
            Id = "r",
            ProductId = "p",
            ActionId = "a",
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
        Assert.Equal("products/p?tab=actions", place.Up?.Url);
        Assert.Empty(place.Menu);
    }

    [Fact]
    public async Task WhatCannotBeReadLeavesTheModule()
    {
        api.Setup(server => server.Send(It.IsAny<GetProduct>(), It.IsAny<CancellationToken>())).ThrowsAsync(new DevError("No such product."));

        Place place = await Find("products/p", signedIn);

        Assert.Equal("Dev", place.Title);
        Assert.Null(place.Current);
        Assert.NotEmpty(place.Menu);
    }

    private Task<Place> Find(string address, Session session)
        => new Places(api.Object).Find(address, session);

    private void Answer<TRequest, TResponse>(TResponse response)
        where TRequest : IRequest<TResponse>
        => api.Setup(server => server.Send(It.Is<IRequest<TResponse>>(request => request is TRequest), It.IsAny<CancellationToken>())).ReturnsAsync(response);

    private SuiteView Suite(bool member, params string[] can)
        => new() { Id = "s", Name = "Tools", State = LifeState.Active, IsMember = member, Can = [.. can] };

    private ProductView Product()
        => new() { Id = "p", SuiteId = "s", Name = "Editor", Kind = ProductKind.Maintained, State = LifeState.Active, Defaults = new(), ApiUrl = string.Empty };

    private ChangeView Change(IReadOnlyList<string> can)
        => new()
        {
            Summary = new()
            {
                Id = "c",
                Number = 4,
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
