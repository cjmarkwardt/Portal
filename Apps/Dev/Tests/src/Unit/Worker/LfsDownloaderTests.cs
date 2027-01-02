namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class LfsDownloaderTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("devlfs-").FullName;

    private readonly byte[] content = [1, 2, 3, 4];

    private readonly string id = Convert.ToHexStringLower(SHA256.HashData([1, 2, 3, 4]));

    private readonly List<(string Address, string? Authorization)> asked = [];

    [Theory]
    [InlineData("https://git.example.test/a/b", true)]
    [InlineData("https://elsewhere.example.test/b", false)]
    public async Task ContentIsDownloadedAndTheTokenStaysWithItsServer(string href, bool isSame)
    {
        LfsDownloader downloader = Downloader(href, content);

        await downloader.Download(Request());

        Assert.Equal(content, await File.ReadAllBytesAsync(Path.Combine(folder, id[..2], id[2..4], id)));
        Assert.Equal("https://git.example.test/team.git/info/lfs/objects/batch", asked[0].Address);
        Assert.StartsWith("Basic ", asked[0].Authorization);
        Assert.Equal(href, asked[1].Address);
        Assert.Equal(isSame, asked[1].Authorization is not null);
    }

    [Theory]
    [InlineData("http://127.0.0.1:1/b", false)]
    [InlineData("https://git.example.test/b", true)]
    public async Task WhatIsNotTheContentOrNotOverHttpsIsRefused(string href, bool isOther)
    {
        LfsDownloader downloader = Downloader(href, isOther ? [9, 9, 9, 9] : content);

        WorkerException refused = await Assert.ThrowsAsync<WorkerException>(() => downloader.Download(Request()));

        Assert.Contains("Git LFS", refused.Message);
        Assert.Empty(Directory.GetFiles(folder, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task WhatIsThereIsNotAskedForAgain()
    {
        LfsDownloader downloader = Downloader("https://git.example.test/b", content);
        await downloader.Download(Request());
        asked.Clear();

        await downloader.Download(Request());

        Assert.Empty(asked);
    }

    public void Dispose()
        => Directory.Delete(folder, true);

    private LfsDownload Request()
        => new()
        {
            Repository = new("https://git.example.test/team.git"),
            Endpoint = new("https://git.example.test/team.git/info/lfs"),
            Objects = [new LfsObject { Id = id, Size = content.Length }],
            Folder = folder,
            UserName = "me",
            Token = "secret",
        };

    private LfsDownloader Downloader(string href, byte[] served)
    {
        Mock<HttpMessageHandler> handler = new();
        handler.Protected().Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage message, CancellationToken _) =>
            {
                asked.Add((message.RequestUri!.AbsoluteUri, message.Headers.Authorization?.ToString()));
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = message.Method == HttpMethod.Post
                        ? new StringContent(JsonSerializer.Serialize(new { objects = new[] { new { oid = id, size = 4, actions = new { download = new { href } } } } }))
                        : new ByteArrayContent(served),
                };
            });
        return new(() => handler.Object);
    }
}
