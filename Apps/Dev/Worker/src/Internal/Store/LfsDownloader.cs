namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Downloads Git LFS content from a server of the internet, which Git LFS itself cannot be held to: it goes past a
/// proxy for the addresses of its own computer.
/// </summary>
internal interface ILfsDownloader
{
    /// <summary>Downloads the objects a folder laid out as Git LFS keeps them does not have yet.</summary>
    /// <param name="request">What to download, from where and as whom.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>A task that completes once all are there.</returns>
    /// <exception cref="WorkerException">Not all could be downloaded.</exception>
    Task Download(LfsDownload request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="connections">Makes what requests go out through.</param>
internal sealed class LfsDownloader(Func<HttpMessageHandler> connections) : ILfsDownloader
{
    private readonly string type = "application/vnd.git-lfs+json";

    private readonly int batch = 100;

    /// <inheritdoc />
    public async Task Download(LfsDownload request, CancellationToken cancellation = default)
    {
        using HttpClient client = new(connections()) { Timeout = Timeout.InfiniteTimeSpan };

        try
        {
            foreach (LfsObject[] objects in request.Objects.DistinctBy(item => item.Id).Where(item => !IsThere(request, item)).Chunk(batch))
            {
                Dictionary<string, (Uri Address, IReadOnlyDictionary<string, string> Headers)> found = await Ask(client, request, objects, cancellation);

                foreach (LfsObject item in objects)
                {
                    (Uri address, IReadOnlyDictionary<string, string> headers) = found.TryGetValue(item.Id, out (Uri Address, IReadOnlyDictionary<string, string> Headers) at) ? at : throw Incomplete();
                    await Store(client, request, item, address, headers, cancellation);
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or KeyNotFoundException or InvalidOperationException or UriFormatException)
        {
            // What the connection refused says why.
            throw exception.InnerException as WorkerException ?? Incomplete();
        }
    }

    private async Task<Dictionary<string, (Uri, IReadOnlyDictionary<string, string>)>> Ask(HttpClient client, LfsDownload request, IReadOnlyList<LfsObject> objects, CancellationToken cancellation)
    {
        string body = JsonSerializer.Serialize(new { operation = "download", transfers = new[] { "basic" }, objects = objects.Select(item => new { oid = item.Id, size = item.Size }) });
        using HttpRequestMessage message = new(HttpMethod.Post, $"{request.Endpoint.AbsoluteUri.TrimEnd('/')}/objects/batch") { Content = new StringContent(body) };
        message.Content.Headers.ContentType = new(type);
        message.Headers.Accept.Add(new(type));
        Authorize(message, request);
        using HttpResponseMessage response = await client.SendAsync(message, cancellation);
        Check(response);
        using JsonDocument answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellation), cancellationToken: cancellation);
        Dictionary<string, (Uri, IReadOnlyDictionary<string, string>)> found = [];

        foreach (JsonElement item in answer.RootElement.GetProperty("objects").EnumerateArray())
        {
            if (item.TryGetProperty("actions", out JsonElement actions) && actions.TryGetProperty("download", out JsonElement download))
            {
                Dictionary<string, string> headers = download.TryGetProperty("header", out JsonElement given) && given.ValueKind == JsonValueKind.Object
                    ? given.EnumerateObject().ToDictionary(header => header.Name, header => header.Value.GetString() ?? "", StringComparer.OrdinalIgnoreCase)
                    : [];
                found[item.GetProperty("oid").GetString() ?? ""] = (new Uri(download.GetProperty("href").GetString() ?? ""), headers);
            }
        }

        return found;
    }

    private async Task Store(HttpClient client, LfsDownload request, LfsObject item, Uri address, IReadOnlyDictionary<string, string> headers, CancellationToken cancellation)
    {
        if (address.Scheme != Uri.UriSchemeHttps)
        {
            throw Incomplete();
        }

        using HttpRequestMessage message = new(HttpMethod.Get, address);

        foreach (KeyValuePair<string, string> header in headers)
        {
            message.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (!headers.ContainsKey("Authorization"))
        {
            Authorize(message, request with { Endpoint = address });
        }

        using HttpResponseMessage response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        Check(response);
        string file = Location(request, item);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // Under its own name only once it is whole, as what is there is not downloaded again.
        string partial = $"{file}.{Guid.NewGuid():N}.partial";
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;

        try
        {
            await using (FileStream target = File.Create(partial))
            await using (Stream source = await response.Content.ReadAsStreamAsync(cancellation))
            {
                byte[] buffer = new byte[81920];

                // No more than the pointer says is taken, whatever the server sends.
                for (int read; size <= item.Size && (read = await source.ReadAsync(buffer, cancellation)) > 0; size += read)
                {
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
                }
            }

            if (size != item.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != item.Id)
            {
                throw Incomplete();
            }

            File.Move(partial, file, true);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    private bool IsThere(LfsDownload request, LfsObject item)
        => new FileInfo(Location(request, item)) is { Exists: true } file && file.Length == item.Size;

    private string Location(LfsDownload request, LfsObject item)
        => Path.Combine(request.Folder, item.Id[..2], item.Id[2..4], item.Id);

    // The token is only for the server the repository is on, not wherever that one points.
    private void Authorize(HttpRequestMessage message, LfsDownload request)
    {
        if (request.Token.Length > 0 && request.Endpoint.Authority == request.Repository.Authority)
        {
            message.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{request.UserName}:{request.Token}")));
        }
    }

    private void Check(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new WorkerException("The repository needs a user name and access token, or those given were refused.");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw Incomplete();
        }
    }

    private WorkerException Incomplete()
        => new("Not all of the repository's Git LFS files could be downloaded.");
}
