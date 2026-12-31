namespace Markwardt.Portal.Client;

/// <summary>
/// The portal's API.
/// </summary>
internal interface IPortalApi
{
    /// <summary>Reads something.</summary>
    /// <exception cref="ApiException">The portal refused.</exception>
    Task<T> Get<T>(string path, CancellationToken cancellation = default);

    /// <summary>Asks for a change and returns what came of it; a refusal is one that is an error.</summary>
    Task<Reply> Post(string path, object? body = null, CancellationToken cancellation = default);

    /// <summary>Asks for a change whose answer is of its own kind.</summary>
    /// <exception cref="ApiException">The portal refused.</exception>
    Task<T> Post<T>(string path, object body, CancellationToken cancellation = default);

    /// <summary>Sends a file.</summary>
    Task<Reply> Upload(string path, byte[] content, string type, CancellationToken cancellation = default);

    /// <summary>Removes something.</summary>
    Task<Reply> Delete(string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class PortalApi(HttpClient http, NavigationManager navigation) : IPortalApi
{
    /// <inheritdoc />
    public async Task<T> Get<T>(string path, CancellationToken cancellation = default)
        => await Read<T>(await Send(() => http.GetAsync(path, cancellation)), cancellation);

    /// <inheritdoc />
    public async Task<Reply> Post(string path, object? body = null, CancellationToken cancellation = default)
    {
        try
        {
            return await Post<Reply>(path, body ?? new { }, cancellation);
        }
        catch (ApiException exception)
        {
            return new Reply { Message = exception.Message, IsError = true };
        }
    }

    /// <inheritdoc />
    public async Task<T> Post<T>(string path, object body, CancellationToken cancellation = default)
        => await Read<T>(await Send(() => http.PostAsync(path, JsonContent.Create(body, body.GetType()), cancellation)), cancellation);

    /// <inheritdoc />
    public async Task<Reply> Upload(string path, byte[] content, string type, CancellationToken cancellation = default)
    {
        using ByteArrayContent body = new(content);
        body.Headers.ContentType = new(type);
        try
        {
            return await Read<Reply>(await Send(() => http.PostAsync(path, body, cancellation)), cancellation);
        }
        catch (ApiException exception)
        {
            return new Reply { Message = exception.Message, IsError = true };
        }
    }

    /// <inheritdoc />
    public async Task<Reply> Delete(string path, CancellationToken cancellation = default)
    {
        try
        {
            return await Read<Reply>(await Send(() => http.DeleteAsync(path, cancellation)), cancellation);
        }
        catch (ApiException exception)
        {
            return new Reply { Message = exception.Message, IsError = true };
        }
    }

    private async Task<HttpResponseMessage> Send(Func<Task<HttpResponseMessage>> request)
    {
        try
        {
            return await request();
        }
        catch (HttpRequestException)
        {
            throw new ApiException("The portal did not answer.");
        }
    }

    private async Task<T> Read<T>(HttpResponseMessage response, CancellationToken cancellation)
    {
        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadFromJsonAsync<T>(cancellation) ?? throw new ApiException("The portal gave no answer.");
            }

            string? reason = null;
            try
            {
                reason = (await response.Content.ReadFromJsonAsync<Failure>(cancellation))?.Error;
            }
            catch (Exception exception) when (exception is System.Text.Json.JsonException or NotSupportedException or KeyNotFoundException)
            {
                // Not one of the portal's refusals, such as a page of whatever is in front of it.
            }

            // The sign-in ended, such as by being disabled or signing out elsewhere.
            if (response.StatusCode == HttpStatusCode.Unauthorized && !new Uri(navigation.Uri).AbsolutePath.StartsWith("/login", StringComparison.Ordinal))
            {
                navigation.NavigateTo($"login?return={Uri.EscapeDataString(new Uri(navigation.Uri).PathAndQuery)}", forceLoad: true);
            }

            throw new ApiException(reason ?? $"The portal answered {(int)response.StatusCode}.");
        }
    }
}
