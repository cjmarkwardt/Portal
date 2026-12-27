namespace Markwardt.Portal;

/// <summary>
/// The releases of GitHub repositories and of release APIs. A source is written as <c>owner/name</c> or as the address
/// of a product in a release API, <c>https://host/api/releases/suite/product</c>.
/// </summary>
internal interface IReleaseSource
{
    /// <summary>Finds the newest release, leaving out drafts and pre-releases, or <see langword="null" /> when there is none. The token is for a release API.</summary>
    Task<ReleaseInfo?> Latest(string source, string? token = null, CancellationToken cancellation = default);

    /// <summary>Gets the release tagged with a version, with or without a leading <c>v</c>, or <see langword="null" /> when there is none.</summary>
    Task<ReleaseInfo?> Tagged(string repository, string version, CancellationToken cancellation = default);

    /// <summary>Downloads a file and checks its size and checksum.</summary>
    Task Download(ReleaseAsset asset, string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed partial class ReleaseSource(HttpClient http, ISettingsStore settings, IAppStore apps, PortalConfig config) : IReleaseSource
{
    private readonly long largest = 512L * 1024 * 1024;

    /// <summary>Gets the name the access token is saved under.</summary>
    public static string TokenSetting { get; } = "github.token";

    /// <summary>Tells whether a text names a repository as <c>owner/name</c>.</summary>
    public static bool IsRepository(string repository)
        => Repository().IsMatch(repository) && !repository.Split('/')[1].All(character => character == '.');

    /// <summary>Reads the <c>owner/name</c> out of what was entered for a repository: its GitHub address, or just those two.</summary>
    /// <returns>The repository, or <see langword="null" /> when the text names none.</returns>
    public static string? RepositoryOf(string address)
        => Address().Match(address.Trim()) is { Success: true } match && IsRepository(match.Groups["name"].Value) ? match.Groups["name"].Value : null;

    /// <summary>Reads the address of a product in a release API out of what was entered.</summary>
    /// <returns>The address, or <see langword="null" /> when the text is not one.</returns>
    public static string? ApiOf(string address)
        => Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri? url)
            && url.Scheme is "http" or "https"
            && url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0
            && url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) is ["api", "releases", var suite, var product, .. var rest]
            && rest is [] or ["latest"]
                ? $"{url.Scheme}://{url.Authority}/api/releases/{suite}/{product}"
                : null;

    /// <inheritdoc />
    public async Task<ReleaseInfo?> Latest(string source, string? token = null, CancellationToken cancellation = default)
        => ApiOf(source) is { } api ? await FetchApi(api, token, cancellation) : await Fetch(source, "latest", cancellation);

    /// <inheritdoc />
    public async Task<ReleaseInfo?> Tagged(string repository, string version, CancellationToken cancellation = default)
        => await Fetch(repository, $"tags/{Uri.EscapeDataString(version)}", cancellation)
            ?? await Fetch(repository, $"tags/v{Uri.EscapeDataString(version)}", cancellation);

    /// <inheritdoc />
    public async Task Download(ReleaseAsset asset, string path, CancellationToken cancellation = default)
    {
        try
        {
            using HttpRequestMessage request = asset.IsDirect
                ? await ApiRequest(asset.Url, asset.Token, cancellation)
                : await Request(await settings.Get(TokenSetting, cancellation) is not null ? asset.ApiUrl : asset.Url, "application/octet-stream", cancellation);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            if (!response.IsSuccessStatusCode)
            {
                throw new PortalException($"Downloading {asset.Name} was answered with {(int)response.StatusCode}.");
            }

            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            byte[] buffer = new byte[81920];
            await using (Stream source = await response.Content.ReadAsStreamAsync(cancellation))
            await using (FileStream target = new(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int count;
                while ((count = await source.ReadAsync(buffer, cancellation)) > 0)
                {
                    total += count;
                    if (total > largest || total > asset.Size)
                    {
                        break;
                    }

                    await target.WriteAsync(buffer.AsMemory(0, count), cancellation);
                    hash.AppendData(buffer, 0, count);
                }
            }

            if (total != asset.Size)
            {
                throw new PortalException($"{asset.Name} did not download completely.");
            }

            if (asset.Sha256 is { } expected && !Convert.ToHexString(hash.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new PortalException($"{asset.Name} does not match the checksum of the release.");
            }
        }
        catch (Exception exception)
        {
            File.Delete(path);
            if (exception is HttpRequestException or IOException)
            {
                throw new PortalException($"{asset.Name} could not be downloaded: {exception.Message}", exception);
            }

            throw;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,39}/[A-Za-z0-9._-]{1,100}\z")]
    private static partial Regex Repository();

    // A page under the repository, such as its releases, names it too.
    [GeneratedRegex(@"^(?:(?:https?://)?(?:www\.)?github\.com/(?<name>[^/?#]+/[^/?#]+?)(?:\.git)?(?:[/?#].*)?|(?<name>[^:]*))\z", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    private async Task<ReleaseInfo?> Fetch(string repository, string path, CancellationToken cancellation)
    {
        if (!IsRepository(repository))
        {
            throw new PortalException("A repository is written as owner/name.");
        }

        try
        {
            using HttpRequestMessage request = await Request($"{config.GitHubApi.TrimEnd('/')}/repos/{repository}/releases/{path}", "application/vnd.github+json", cancellation);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            using HttpResponseMessage response = await http.SendAsync(request, limit.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                throw new PortalException("GitHub refused the request, probably because of its rate limit. Add an access token in System, or try later.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new PortalException($"GitHub answered {(int)response.StatusCode} for {repository}.");
            }

            using JsonDocument document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(limit.Token), cancellationToken: limit.Token);
            return Read(document.RootElement);
        }
        catch (OperationCanceledException exception) when (!cancellation.IsCancellationRequested)
        {
            throw new PortalException("GitHub did not answer in time.", exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PortalException($"A release of {repository} could not be read: {exception.Message}", exception);
        }
    }

    private async Task<ReleaseInfo?> FetchApi(string api, string? token, CancellationToken cancellation)
    {
        try
        {
            using HttpRequestMessage request = await ApiRequest($"{api}/latest", token, cancellation);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            using HttpResponseMessage response = await http.SendAsync(request, limit.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new PortalException("The release address refused the request: check the token.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new PortalException($"{api} answered {(int)response.StatusCode}.");
            }

            using JsonDocument document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(limit.Token), cancellationToken: limit.Token);
            return ReadApi(document.RootElement, api, token);
        }
        catch (OperationCanceledException exception) when (!cancellation.IsCancellationRequested)
        {
            throw new PortalException($"{api} did not answer in time.", exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new PortalException($"A release of {api} could not be read: {exception.Message}", exception);
        }
    }

    private ReleaseInfo ReadApi(JsonElement release, string api, string? token)
    {
        string version = release.GetProperty("version").GetString() ?? string.Empty;
        if (!ReleaseVersion.IsSafe(version) || !Version.TryParse(version, out _))
        {
            throw new PortalException($"'{version}' is not a version.");
        }

        List<ReleaseAsset> assets = [];
        foreach (JsonElement item in release.GetProperty("files").EnumerateArray())
        {
            Uri url = new(item.GetProperty("url").GetString()!, UriKind.Absolute);
            if (url.Scheme is not ("http" or "https"))
            {
                throw new PortalException("A release file has no web address.");
            }

            assets.Add(new ReleaseAsset
            {
                Name = item.GetProperty("name").GetString()!,
                Url = url.AbsoluteUri,
                ApiUrl = url.AbsoluteUri,
                Size = item.GetProperty("size").GetInt64(),
                Sha256 = item.GetProperty("sha256").GetString() ?? throw new PortalException("A release file has no checksum."),
                IsDirect = true,

                // The token is for the address it was entered with, not for wherever a release sends the download.
                Token = url.GetLeftPart(UriPartial.Authority) == new Uri(api).GetLeftPart(UriPartial.Authority) ? token : null,
            });
        }

        return new ReleaseInfo { Version = version, Assets = assets };
    }

    private async Task<HttpRequestMessage> ApiRequest(string address, string? token, CancellationToken cancellation)
    {
        Uri url = new(address);
        HttpRequestMessage request = new(HttpMethod.Get, url);

        // A module of this portal serves releases too, and is reached here rather than by way of the outside world.
        string domain = $".{config.Domain}";
        Uri own = new(config.PortalUrl);
        if (url.Scheme == own.Scheme && url.Port == own.Port && url.Host.EndsWith(domain, StringComparison.OrdinalIgnoreCase)
            && await apps.FindBySubdomain(url.Host[..^domain.Length].ToLowerInvariant(), cancellation) is not null)
        {
            request.RequestUri = new UriBuilder(url) { Scheme = Uri.UriSchemeHttp, Host = "127.0.0.1", Port = config.Port }.Uri;
            request.Headers.Host = url.Authority;
        }

        request.Headers.UserAgent.ParseAdd("Portal-Updater");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private async Task<HttpRequestMessage> Request(string url, string accept, CancellationToken cancellation)
    {
        HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Portal-Updater");
        request.Headers.Accept.ParseAdd(accept);

        // The token goes to the API only; .NET also drops it when a download is redirected elsewhere.
        if (url.StartsWith(config.GitHubApi.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase) && await settings.Get(TokenSetting, cancellation) is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private ReleaseInfo? Read(JsonElement release)
    {
        string tag = release.GetProperty("tag_name").GetString() ?? string.Empty;
        string version = tag.StartsWith('v') || tag.StartsWith('V') ? tag[1..] : tag;
        if (!ReleaseVersion.IsSafe(version))
        {
            throw new PortalException($"The tag '{tag}' of a release is not a version.");
        }

        List<ReleaseAsset> assets = [];
        foreach (JsonElement item in release.GetProperty("assets").EnumerateArray())
        {
            string? digest = item.TryGetProperty("digest", out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            assets.Add(new ReleaseAsset
            {
                Name = item.GetProperty("name").GetString()!,
                Label = item.TryGetProperty("label", out JsonElement label) && label.ValueKind == JsonValueKind.String ? label.GetString() : null,
                Url = item.GetProperty("browser_download_url").GetString()!,
                ApiUrl = item.GetProperty("url").GetString()!,
                Size = item.GetProperty("size").GetInt64(),
                Sha256 = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest["sha256:".Length..] : null,
            });
        }

        return new ReleaseInfo { Version = version, Assets = assets };
    }
}
