namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Talks to Dev as this runner.
/// </summary>
internal interface IDevClient
{
    /// <summary>Sends a runner request.</summary>
    /// <typeparam name="TResponse">What it is answered with.</typeparam>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="HttpRequestException">Dev could not be reached or refused.</exception>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default);

    /// <summary>Writes the content of one of a job's files into a file.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="sha256">The content's checksum.</param>
    /// <param name="file">The file to write.</param>
    /// <param name="cancellation">Cancels the download.</param>
    /// <returns>A task that completes once the file is written.</returns>
    Task Download(string jobId, string sha256, string file, CancellationToken cancellation = default);

    /// <summary>Sends a file a job made.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="name">Its name or path.</param>
    /// <param name="file">The file.</param>
    /// <param name="cancellation">Cancels the upload.</param>
    /// <returns>A task that completes once Dev has it.</returns>
    Task Upload(string jobId, string name, string file, CancellationToken cancellation = default);

    /// <summary>Writes the content of an address of Dev into a file.</summary>
    /// <param name="url">The address, absolute or relative to Dev.</param>
    /// <param name="file">The file to write.</param>
    /// <param name="cancellation">Cancels the download.</param>
    /// <returns>A task that completes once the file is written.</returns>
    Task Fetch(string url, string file, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="http">Sends the requests.</param>
/// <param name="config">The sign-in.</param>
internal sealed class DevClient(HttpClient http, RunnerConfig config) : IDevClient
{
    private readonly Uri root = new(config.Url.TrimEnd('/') + "/");

    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        using HttpRequestMessage message = Message(HttpMethod.Post, DevRoutes.Runner + request.GetType().Name);
        message.Content = JsonContent.Create(request, request.GetType(), options: DevJson.Options);
        using HttpResponseMessage response = await http.SendAsync(message, cancellation);
        await Require(response, cancellation);
        return await response.Content.ReadFromJsonAsync<TResponse>(DevJson.Options, cancellation)
            ?? throw new HttpRequestException("Dev answered with nothing.");
    }

    /// <inheritdoc />
    public Task Download(string jobId, string sha256, string file, CancellationToken cancellation = default)
        => Fetch($"{DevRoutes.RunnerBlob}{Uri.EscapeDataString(jobId)}?sha256={Uri.EscapeDataString(sha256)}", file, cancellation);

    /// <inheritdoc />
    public async Task Upload(string jobId, string name, string file, CancellationToken cancellation = default)
    {
        await using FileStream stream = File.OpenRead(file);
        using HttpRequestMessage message = Message(HttpMethod.Post, $"{DevRoutes.RunnerUpload}{Uri.EscapeDataString(jobId)}?name={Uri.EscapeDataString(name)}");
        message.Content = new StreamContent(stream);
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using HttpResponseMessage response = await http.SendAsync(message, cancellation);
        await Require(response, cancellation);
    }

    /// <inheritdoc />
    public async Task Fetch(string url, string file, CancellationToken cancellation = default)
    {
        using HttpRequestMessage message = Message(HttpMethod.Get, url);
        using HttpResponseMessage response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        await Require(response, cancellation);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await using FileStream stream = File.Create(file);
        await response.Content.CopyToAsync(stream, cancellation);
    }

    private HttpRequestMessage Message(HttpMethod method, string url)
    {
        Uri address = new(root, url);
        HttpRequestMessage message = new(method, address);

        // The token is for Dev alone, wherever an address it gave may lead.
        if (address.Authority == root.Authority)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.Token);
        }

        return message;
    }

    private async Task Require(HttpResponseMessage response, CancellationToken cancellation)
    {
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync(cancellation);
            throw new HttpRequestException($"Dev refused ({(int)response.StatusCode}): {(body.Length > 300 ? body[..300] : body)}", null, response.StatusCode);
        }
    }
}
