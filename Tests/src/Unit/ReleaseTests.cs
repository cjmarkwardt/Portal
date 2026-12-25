namespace Markwardt.Portal.Tests.Unit;

public sealed class ReleaseTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly Mock<ISettingsStore> settings = new();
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

    private FakeHandler Answer(HttpStatusCode status, string body)
        => new(_ => new HttpResponseMessage(status) { Content = new StringContent(body) });

    private ReleaseSource Source(FakeHandler handler)
        => new(new HttpClient(handler), settings.Object, Make.Config());
}
