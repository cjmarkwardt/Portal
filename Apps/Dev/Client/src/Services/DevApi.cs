namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Dev's interface on the server.
/// </summary>
internal interface IDevApi
{
    /// <summary>Sends a request and returns its answer.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="DevError">The server refused or did not answer.</exception>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default);

    /// <summary>
    /// Uploads a file to attach, a large one in parts, going on from the last that arrived when a send breaks off.
    /// </summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="open">Opens the file from its start, and again should an earlier part be wanted.</param>
    /// <param name="size">The size of the file in bytes.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The attachment.</returns>
    /// <exception cref="DevError">The server refused or did not answer.</exception>
    Task<Attachment> Upload(string suiteId, string name, Func<Stream> open, long size, CancellationToken cancellation = default);

    /// <summary>Turns recorded audio into text.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="productId">The product being typed about.</param>
    /// <param name="audio">A WAV recording.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The text.</returns>
    /// <exception cref="DevError">The server refused or did not answer.</exception>
    Task<string> Dictate(string suiteId, string productId, ReadOnlyMemory<byte> audio, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class DevApi(HttpClient http) : IDevApi
{
    private readonly TimeSpan firstPause = TimeSpan.FromSeconds(1);
    private readonly TimeSpan longestPause = TimeSpan.FromSeconds(15);
    private readonly TimeSpan patience = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        using StringContent content = new(JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), Encoding.UTF8, "application/json");
        return await Post<TResponse>(DevRoutes.Rpc + request.GetType().Name, content, cancellation);
    }

    /// <inheritdoc />
    public async Task<Attachment> Upload(string suiteId, string name, Func<Stream> open, long size, CancellationToken cancellation = default)
    {
        string path = $"{DevRoutes.Attachments}?suite={Uri.EscapeDataString(suiteId)}&name={Uri.EscapeDataString(name)}";
        if (size > DevRoutes.PartSize)
        {
            return await UploadParts(path, open, size, cancellation);
        }

        await using Stream source = open();
        using MemoryStream copy = new();
        await source.CopyToAsync(copy, cancellation);
        using ReadOnlyMemoryContent body = new(copy.ToArray());
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return await Post<Attachment>(path, body, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> Dictate(string suiteId, string productId, ReadOnlyMemory<byte> audio, CancellationToken cancellation = default)
    {
        using ReadOnlyMemoryContent body = new(audio);
        body.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        return (await Post<TextResult>($"{DevRoutes.Dictation}?suite={Uri.EscapeDataString(suiteId)}&product={Uri.EscapeDataString(productId)}", body, cancellation)).Text;
    }

    private async Task<TResponse> Post<TResponse>(string path, HttpContent content, CancellationToken cancellation = default)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(path, content, cancellation);
            string json = await response.Content.ReadAsStringAsync(cancellation);
            if (response.IsSuccessStatusCode)
            {
                return JsonSerializer.Deserialize<TResponse>(json, DevJson.Options) ?? throw new DevError("The server gave no answer.");
            }

            throw new DevError(Reason(json) ?? $"The server answered {(int)response.StatusCode}.", response.StatusCode);
        }
        catch (HttpRequestException)
        {
            throw new DevError("The server did not answer.");
        }
        catch (JsonException)
        {
            throw new DevError("The server's answer is not understood.");
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new DevError("The server took too long to answer.");
        }
    }

    // Only one part is held at a time, so that a large file does not fill the browser's memory.
    private async Task<Attachment> UploadParts(string path, Func<Stream> open, long size, CancellationToken cancellation = default)
    {
        string upload = Guid.NewGuid().ToString("N");
        byte[] buffer = new byte[DevRoutes.PartSize];
        Stream source = open();
        try
        {
            long read = 0;
            long start = 0;
            int held = 0;
            long offset = 0;
            int setbacks = 0;
            while (true)
            {
                if (offset != start || held == 0)
                {
                    // The browser only reads a file forwards, so an earlier part takes reading it again.
                    if (offset < read)
                    {
                        await source.DisposeAsync();
                        source = open();
                        read = 0;
                    }

                    while (read < offset)
                    {
                        int skipped = (int)Math.Min(buffer.Length, offset - read);
                        await source.ReadExactlyAsync(buffer.AsMemory(0, skipped), cancellation);
                        read += skipped;
                    }

                    start = offset;
                    held = (int)Math.Min(buffer.Length, size - offset);
                    await source.ReadExactlyAsync(buffer.AsMemory(0, held), cancellation);
                    read += held;
                }

                JsonElement answer = await Part($"{path}&upload={upload}&offset={offset}&size={size}", buffer.AsMemory(0, held), cancellation);
                if (!answer.TryGetProperty("received", out JsonElement received))
                {
                    return answer.Deserialize<Attachment>(DevJson.Options) ?? throw new DevError("The server gave no answer.");
                }

                long arrived = Math.Clamp(received.GetInt64(), 0, size);
                if (arrived <= offset && ++setbacks > 10)
                {
                    throw new DevError("The file did not arrive.");
                }

                offset = arrived;
            }
        }
        catch (IOException)
        {
            throw new DevError("The file could not be read.");
        }
        finally
        {
            await source.DisposeAsync();
        }
    }

    // Tried again while the server does not answer, or what stands in front of it says that it is away.
    private async Task<JsonElement> Part(string path, ReadOnlyMemory<byte> part, CancellationToken cancellation = default)
    {
        TimeSpan pause = firstPause;
        TimeSpan waited = TimeSpan.Zero;
        while (true)
        {
            try
            {
                using ReadOnlyMemoryContent body = new(part);
                body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                return await Post<JsonElement>(path, body, cancellation);
            }
            catch (DevError error) when (IsPassing(error.Status) && waited < patience)
            {
                await Task.Delay(pause, cancellation);
                waited += pause;
                pause = pause * 2 < longestPause ? pause * 2 : longestPause;
            }
        }
    }

    private bool IsPassing(HttpStatusCode? status)
        => status is null or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout || (int)status is >= 520 and <= 524;

    private string? Reason(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out JsonElement error) ? error.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
