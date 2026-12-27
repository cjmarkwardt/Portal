namespace Markwardt.Portal.Tests.Unit;

public sealed class ReleaseTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<ISettingsStore> settings = new();
    private readonly Mock<IAppStore> apps = new();
    private readonly byte[] content = Encoding.UTF8.GetBytes("the file");

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task TheNewestReleaseIsReadFromGitHub()
    {
        FakeHandler handler = Answer(HttpStatusCode.OK, """{"tag_name":"v1.2.0","assets":[{"name":"app.zip","browser_download_url":"https://github.com/o/n/app.zip","url":"https://api.github.com/assets/1","size":8,"digest":"sha256:abc"}]}""");
        settings.Setup(s => s.Get("github.token", default)).ReturnsAsync("secret");

        ReleaseInfo? release = await Source(handler).Latest("o/n");

        Assert.Equal("1.2.0", release!.Version);
        Assert.Equal("abc", Assert.Single(release.Assets).Sha256);
        Assert.Equal("https://api.github.com/repos/o/n/releases/latest", handler.Requests[0].RequestUri!.ToString());
        Assert.Equal("secret", handler.Requests[0].Headers.Authorization!.Parameter);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"tag_name":"../x","assets":[]}""")]
    public async Task ProblemsAreExplained(HttpStatusCode status, string body)
        => await Assert.ThrowsAsync<PortalException>(() => Source(Answer(status, body)).Latest("o/n"));

    [Fact]
    public async Task NoReleaseIsNotAProblem()
    {
        Assert.Null(await Source(Answer(HttpStatusCode.NotFound, "")).Latest("o/n"));
        await Assert.ThrowsAsync<PortalException>(() => Source(Answer(HttpStatusCode.NotFound, "")).Latest("nonsense"));
    }

    [Fact]
    public async Task DownloadsAreCheckedAgainstSizeAndChecksum()
    {
        FakeHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) });
        ReleaseSource source = Source(handler);
        ReleaseAsset asset = new() { Name = "f", Url = "https://elsewhere.test/f", ApiUrl = "https://api.github.com/assets/1", Size = content.Length, Sha256 = Convert.ToHexString(SHA256.HashData(content)) };

        await source.Download(asset, folder.File("good"));
        Assert.Equal(content, await File.ReadAllBytesAsync(folder.File("good")));
        foreach (ReleaseAsset wrong in (ReleaseAsset[])[asset with { Size = 3 }, asset with { Size = 100 }, asset with { Sha256 = "00" }])
        {
            await Assert.ThrowsAsync<PortalException>(() => source.Download(wrong, folder.File("bad")));
            Assert.False(File.Exists(folder.File("bad")));
        }

        // Without a token the public address is used, which never gets one.
        Assert.All(handler.Requests, request => Assert.Null(request.Headers.Authorization));
        settings.Setup(s => s.Get("github.token", default)).ReturnsAsync("secret");
        await source.Download(asset, folder.File("private"));
        Assert.Equal("https://api.github.com/assets/1", handler.Requests[^1].RequestUri!.ToString());
        Assert.Equal("secret", handler.Requests[^1].Headers.Authorization!.Parameter);
    }

    [Theory]
    [InlineData("https://dev.example.test/api/releases/s/p", "https://dev.example.test/api/releases/s/p")]
    [InlineData(" http://host:81/api/releases/s/p/latest/ ", "http://host:81/api/releases/s/p")]
    [InlineData("https://dev.example.test/api/releases/s", null)]
    [InlineData("https://dev.example.test/api/releases/s/p?x=1", null)]
    [InlineData("https://user@dev.example.test/api/releases/s/p", null)]
    [InlineData("https://github.com/owner/name", null)]
    [InlineData("owner/name", null)]
    public void AReleaseAddressIsToldFromARepository(string address, string? api)
        => Assert.Equal(api, ReleaseSource.ApiOf(address));

    [Fact]
    public async Task TheTokenGoesOnlyToTheAddressItWasGivenFor()
    {
        FakeHandler handler = Answer(HttpStatusCode.OK, """{"version":"1.2.3","files":[{"name":"app.dll","size":8,"sha256":"abc","url":"https://releases.test/f/app.dll"},{"name":"other","size":1,"sha256":"d","url":"https://elsewhere.test/other"}]}""");

        ReleaseInfo? release = await Source(handler).Latest("https://releases.test/api/releases/s/p", "secret");

        Assert.Equal("1.2.3", release!.Version);
        Assert.Equal(["secret", null], release.Assets.Select(asset => asset.Token));
        Assert.All(release.Assets, asset => Assert.True(asset.IsDirect));
        Assert.Equal("https://releases.test/api/releases/s/p/latest", handler.Requests[0].RequestUri!.ToString());
        Assert.Equal("secret", handler.Requests[0].Headers.Authorization!.Parameter);
    }

    [Theory]
    [InlineData("""{"version":"one","files":[]}""")]
    [InlineData("""{"version":"1.0.0","files":[{"name":"app.dll","size":1,"sha256":"a","url":"file:///etc/passwd"}]}""")]
    [InlineData("""{"version":"1.0.0","files":[{"name":"app.dll","size":1,"sha256":null,"url":"https://releases.test/app.dll"}]}""")]
    public async Task AReleaseThatCannotBeTrustedIsRefused(string body)
        => await Assert.ThrowsAsync<PortalException>(() => Source(Answer(HttpStatusCode.OK, body)).Latest("https://releases.test/api/releases/s/p"));

    [Fact]
    public async Task AModuleOfThisPortalIsReachedOnItsOwnPort()
    {
        apps.Setup(a => a.FindBySubdomain("dev", It.IsAny<CancellationToken>())).ReturnsAsync(Make.App("dev"));
        FakeHandler handler = Answer(HttpStatusCode.NotFound, "");
        PortalConfig config = Make.Config();

        Assert.Null(await Source(handler).Latest($"{config.Url("dev")}/api/releases/s/p"));
        Assert.Null(await Source(handler).Latest($"{config.Url("unknown")}/api/releases/s/p"));

        Assert.Equal($"http://127.0.0.1:{config.Port}/api/releases/s/p/latest", handler.Requests[0].RequestUri!.ToString());
        Assert.Equal(new Uri(config.Url("dev")).Authority, handler.Requests[0].Headers.Host);
        Assert.Equal($"{config.Url("unknown")}/api/releases/s/p/latest", handler.Requests[1].RequestUri!.ToString());
        Assert.Null(handler.Requests[1].Headers.Host);
    }

    private FakeHandler Answer(HttpStatusCode status, string body)
        => new(_ => new HttpResponseMessage(status) { Content = new StringContent(body) });

    private ReleaseSource Source(FakeHandler handler)
        => new(new HttpClient(handler), settings.Object, apps.Object, Make.Config());
}
