namespace Markwardt.Portal.Dev.Tests;

/// <summary>Who the runner listens to on its computer.</summary>
public sealed class LocalServerTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("local-server-").FullName;

    public void Dispose()
        => Directory.Delete(folder, true);

    [Theory]
    [InlineData("https://dev.example", null, true, 200)]
    [InlineData("https://other.example", null, true, 403)]
    [InlineData(null, null, true, 403)]
    [InlineData("https://dev.example", "rebound.example", true, 403)]
    [InlineData("https://dev.example", null, false, 403)]
    public async Task OnlyDevsPagesOfTheRunnersOwnUserAreAnswered(string? origin, string? host, bool isOwner, int status)
    {
        Mock<ILocalDesk> desk = new();
        desk.Setup(item => item.Start(It.IsAny<LocalRun>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Done());
        Mock<ILocalCallers> callers = new();
        callers.Setup(item => item.IsOwner(It.IsAny<int>(), It.IsAny<int>())).Returns(isOwner);
        int port = FreePort();
        await using IAsyncDisposable? listening = await new LocalServer(At("https://dev.example/"), callers.Object, [port], TextWriter.Null).Start(desk.Object);
        using HttpClient http = new();
        using HttpRequestMessage request = new(HttpMethod.Post, $"http://127.0.0.1:{port}/LocalRun")
        {
            Content = new StringContent("""{"runId":"run","ticket":"ticket"}""", System.Text.Encoding.UTF8, "application/json"),
        };
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        request.Headers.Host = host is null ? null : $"{host}:{port}";

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(status, (int)response.StatusCode);
        desk.Verify(item => item.Start(It.IsAny<LocalRun>(), It.IsAny<CancellationToken>()), status == 200 ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(nameof(GetLocalFiles), """{"changeId":"change"}""")]
    [InlineData(nameof(GetLocalFile), """{"changeId":"change","path":"out/a.txt"}""")]
    [InlineData(nameof(LocalSaveFile), """{"changeId":"change","path":"out/a.txt"}""")]
    public async Task ALocalFileIsAskedOfTheRunner(string name, string body)
    {
        Mock<ILocalDesk> desk = new();
        desk.Setup(item => item.Files(It.IsAny<GetLocalFiles>(), It.IsAny<CancellationToken>())).ReturnsAsync(new LocalListing());
        desk.Setup(item => item.ReadFile(It.IsAny<GetLocalFile>(), It.IsAny<CancellationToken>())).ReturnsAsync(new FileContent { Path = "out/a.txt" });
        desk.Setup(item => item.SaveFile(It.IsAny<LocalSaveFile>(), It.IsAny<CancellationToken>())).ReturnsAsync(new LocalSaved { Name = "a.txt" });
        int port = FreePort();
        await using IAsyncDisposable? listening = await new LocalServer(At("https://dev.example"), Mock.Of<ILocalCallers>(item => item.IsOwner(It.IsAny<int>(), It.IsAny<int>())), [port], TextWriter.Null).Start(desk.Object);
        using HttpClient http = new();
        using HttpRequestMessage request = new(HttpMethod.Post, $"http://127.0.0.1:{port}/{name}") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Add("Origin", "https://dev.example");

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Single(desk.Invocations);
    }

    [Fact]
    public async Task TheBrowsersQuestionAheadOfARequestAllowsTheLocalNetwork()
    {
        int port = FreePort();
        await using IAsyncDisposable? listening = await new LocalServer(At("https://dev.example"), new LocalCallers(), [port], TextWriter.Null).Start(new Mock<ILocalDesk>().Object);
        using HttpClient http = new();
        using HttpRequestMessage request = new(HttpMethod.Options, $"http://127.0.0.1:{port}/LocalRun");
        request.Headers.Add("Origin", "https://dev.example");

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(204, (int)response.StatusCode);
        Assert.Equal("https://dev.example", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Private-Network")));
    }

    [Fact]
    public async Task APageAtDevsNewAddressIsAnsweredOnceDevSaysSoItself()
    {
        string url = "https://dev.example";
        Mock<IDevAddress> address = new();
        address.Setup(item => item.Url).Returns(() => url);
        address.Setup(item => item.Ask(It.IsAny<CancellationToken>())).Callback(() => url = "https://new.example").Returns(Task.CompletedTask);
        int port = FreePort();
        await using IAsyncDisposable? listening = await new LocalServer(address.Object, new LocalCallers(), [port], TextWriter.Null).Start(new Mock<ILocalDesk>().Object);
        using HttpClient http = new();
        async Task<int> Asked(string origin)
        {
            using HttpRequestMessage request = new(HttpMethod.Options, $"http://127.0.0.1:{port}/LocalRun");
            request.Headers.Add("Origin", origin);
            using HttpResponseMessage response = await http.SendAsync(request);
            return (int)response.StatusCode;
        }

        Assert.Equal((204, 403), (await Asked("https://new.example"), await Asked("https://other.example")));
    }

    [Fact]
    public async Task TheSignalToStopIsLeftToTheRunner()
    {
        await using IAsyncDisposable? listening = await new LocalServer(At("https://dev.example"), new LocalCallers(), [FreePort()], TextWriter.Null).Start(new Mock<ILocalDesk>().Object);

        Assert.IsType<EmbeddedLifetime>(Assert.IsType<WebApplication>(listening).Services.GetRequiredService<IHostLifetime>());
    }

    [Fact]
    public void TheUserOfALoopbackConnectionIsReadFromTheKernelsTable()
    {
        string table = Path.Combine(folder, "tcp");
        File.WriteAllLines(table,
        [
            "  sl  local_address rem_address   st tx_queue rx_queue tr tm->when retrnsmt   uid  timeout inode",
            "   0: 0100007F:BACD 00000000:0000 0A 00000000:00000000 00:00000000 00000000  1000        0 1 1",
            "   1: 0100007F:D431 0100007F:BACD 01 00000000:00000000 00:00000000 00000000  1001        0 2 1",
            "   2: 0000000000000000FFFF00000100007F:D432 0000000000000000FFFF00000100007F:BACD 01 00000000:00000000 00:00000000 00000000  1002        0 3 1",
        ]);
        LocalCallers callers = new();

        Assert.Equal("1001", callers.Owner([table], 0xD431, 0xBACD));
        Assert.Equal("1002", callers.Owner([table], 0xD432, 0xBACD));
        Assert.Null(callers.Owner([table], 0xD433, 0xBACD));
    }

    private IDevAddress At(string url)
        => Mock.Of<IDevAddress>(item => item.Url == url);

    private int FreePort()
    {
        using System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }
}
