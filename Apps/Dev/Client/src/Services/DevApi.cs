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

    /// <summary>Uploads a file to attach.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="content">The file.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The attachment.</returns>
    /// <exception cref="DevError">The server refused or did not answer.</exception>
    Task<Attachment> Upload(string suiteId, string name, Stream content, CancellationToken cancellation = default);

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
    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        using StringContent content = new(JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), Encoding.UTF8, "application/json");
        return await Post<TResponse>(DevRoutes.Rpc + request.GetType().Name, content, cancellation);
    }

    /// <inheritdoc />
    public async Task<Attachment> Upload(string suiteId, string name, Stream content, CancellationToken cancellation = default)
    {
        using StreamContent body = new(content);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return await Post<Attachment>($"{DevRoutes.Attachments}?suite={Uri.EscapeDataString(suiteId)}&name={Uri.EscapeDataString(name)}", body, cancellation);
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
