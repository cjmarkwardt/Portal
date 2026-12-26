namespace Markwardt.Portal.Tests;

/// <summary>
/// The parts of the GitHub API the portal uses, with releases the test publishes.
/// </summary>
internal sealed class FakeGitHub : IAsyncDisposable
{
    private readonly Dictionary<string, (string Tag, string Asset, byte[] Content)> releases = [];
    private readonly Dictionary<string, byte[]> files = [];
    private WebApplication app = null!;

    /// <summary>Gets the address of the API.</summary>
    public string Url { get; private set; } = string.Empty;

    /// <summary>Starts listening.</summary>
    public async Task Start()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        app = builder.Build();
        app.MapGet("/repos/{owner}/{name}/releases/latest", (string owner, string name) =>
        {
            if (!releases.TryGetValue($"{owner}/{name}", out (string Tag, string Asset, byte[] Content) release))
            {
                return Results.NotFound();
            }

            string id = $"{owner}-{name}-{release.Tag}";
            files[id] = release.Content;
            return Results.Json(new
            {
                tag_name = release.Tag,
                assets = new[]
                {
                    new
                    {
                        name = release.Asset,
                        browser_download_url = $"{Url}/download/{id}",
                        url = $"{Url}/download/{id}",
                        size = release.Content.Length,
                        digest = $"sha256:{Convert.ToHexStringLower(SHA256.HashData(release.Content))}",
                    },
                },
            });
        });
        app.MapGet("/download/{id}", (string id) => Results.Bytes(files[id]));
        await app.StartAsync();
        Url = app.Urls.First();
    }

    /// <summary>Makes a release the newest one of a repository.</summary>
    public void Publish(string repository, string tag, byte[] content, string asset = "app.dll")
        => releases[repository] = (tag, asset, content);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
        => await app.DisposeAsync();
}
