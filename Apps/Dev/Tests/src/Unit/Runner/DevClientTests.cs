namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner on Dev's computer: files come directly only once what answers there has proved it knows the token.</summary>
public sealed class DevClientTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("client-").FullName;

    public void Dispose()
        => Directory.Delete(folder, true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FilesComeDirectlyOnlyAfterProof(bool isHonest)
    {
        List<(Uri Address, string? Host, bool IsSigned)> asked = [];
        using HttpClient http = new(new Handler(async request =>
        {
            asked.Add((request.RequestUri!, request.Headers.Host, request.Headers.Authorization is not null));
            if (request.RequestUri!.AbsolutePath.EndsWith(nameof(ProveServer), StringComparison.Ordinal))
            {
                ProveServer prove = (await request.Content!.ReadFromJsonAsync<ProveServer>(DevJson.Options))!;
                string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(isHonest ? "token" : "other")));
                string proof = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(prove.Nonce)));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ServerProof { Proof = proof }, options: DevJson.Options) };
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("content") };
        }));
        DevClient client = new(http, "https://dev.example", "token");

        bool isDirect = await client.Connect(5080, "dev.example", "runner");
        await client.Download("job", "sha", Path.Combine(folder, "file"));

        Assert.Equal(isHonest, isDirect);
        Assert.False(asked[0].IsSigned);
        Assert.Equal(isHonest ? "127.0.0.1" : "dev.example", asked[1].Address.Host);
        Assert.True(asked[1].IsSigned);
        Assert.Equal("content", await File.ReadAllTextAsync(Path.Combine(folder, "file")));
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => answer(request);
    }
}
