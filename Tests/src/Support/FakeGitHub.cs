namespace Markwardt.Portal.Tests;

/// <summary>
/// The parts of the GitHub API the portal uses, with releases the test publishes.
/// </summary>
internal sealed class FakeGitHub : IAsyncDisposable
{
    private readonly Dictionary<(string Repository, string Tag), IReadOnlyList<(string Name, byte[] Content, string? Label)>> releases = [];
    private readonly Dictionary<string, string> newest = [];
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
            newest.TryGetValue($"{owner}/{name}", out string? tag) ? Answer($"{owner}/{name}", tag) : Results.NotFound());
        app.MapGet("/repos/{owner}/{name}/releases/tags/{tag}", (string owner, string name, string tag) => Answer($"{owner}/{name}", tag));
        app.MapGet("/download/{id}", (string id) => Results.Bytes(files[id]));
        await app.StartAsync();
        Url = app.Urls.First();
    }

    /// <summary>Publishes a release of the Dev module.</summary>
    public async Task PublishDev(string tag)
        => Publish("owner/dev", tag, await Published.Dev());

    /// <summary>Makes a release with one file the newest one of a repository.</summary>
    public void Publish(string repository, string tag, byte[] content, string asset = "app.dll")
        => Publish(repository, tag, (asset, content, null));

    /// <summary>Makes a release the newest one of a repository.</summary>
    public void Publish(string repository, string tag, params (string Name, byte[] Content, string? Label)[] assets)
    {
        releases[(repository, tag)] = assets;
        newest[repository] = tag;
    }

    private IResult Answer(string repository, string tag)
    {
        if (!releases.TryGetValue((repository, tag), out IReadOnlyList<(string Name, byte[] Content, string? Label)>? assets))
        {
            return Results.NotFound();
        }

        return Results.Json(new
        {
            tag_name = tag,
            assets = assets.Select(asset =>
            {
                string id = $"{repository.Replace('/', '-')}-{tag}-{asset.Name}";
                files[id] = asset.Content;
                return new
                {
                    name = asset.Name,
                    label = asset.Label,
                    browser_download_url = $"{Url}/download/{id}",
                    url = $"{Url}/download/{id}",
                    size = asset.Content.Length,
                    digest = $"sha256:{Convert.ToHexStringLower(SHA256.HashData(asset.Content))}",
                };
            }),
        });
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
        => await app.DisposeAsync();
}
