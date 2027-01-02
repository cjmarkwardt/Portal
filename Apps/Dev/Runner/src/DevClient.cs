namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Talks to Dev as this runner. What a job sends and fetches is held and tried again while Dev cannot take it, as
/// in maintenance.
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

    /// <summary>
    /// Has files fetched straight from Dev where it runs on this computer, once what answers there has shown that it is
    /// the Dev that knows the token, which it is not given before.
    /// </summary>
    /// <param name="port">The port Dev answers on directly.</param>
    /// <param name="host">The host it is asked for there.</param>
    /// <param name="id">Whose token is proved: the registration's identifier, or <c>run.{suite}.{run}</c>.</param>
    /// <param name="cancellation">Cancels the check.</param>
    /// <returns>Whether files now come directly.</returns>
    Task<bool> Connect(int port, string host, string id, CancellationToken cancellation = default);

    /// <summary>Reads what an address of Dev answers as it arrives, straight from Dev where it runs on this computer.</summary>
    /// <param name="path">The address, relative to Dev.</param>
    /// <param name="request">What is posted, or null to get.</param>
    /// <param name="offset">Where in the content to start.</param>
    /// <param name="take">Takes the content.</param>
    /// <param name="cancellation">Cancels the reading.</param>
    /// <returns>A task that completes once it was taken.</returns>
    /// <exception cref="HttpRequestException">Dev refused.</exception>
    /// <exception cref="IOException">It was cut off.</exception>
    Task Read(string path, ReadOnlyMemory<byte>? request, long offset, Func<Stream, CancellationToken, Task> take, CancellationToken cancellation = default);

    /// <summary>Sends content in parts, going on from what Dev has of it.</summary>
    /// <typeparam name="T">What Dev answers once it has all.</typeparam>
    /// <param name="path">The address, relative to Dev.</param>
    /// <param name="upload">What names the content, 32 hexadecimal digits: the same for the same content.</param>
    /// <param name="size">Its size.</param>
    /// <param name="read">Gives a part, from where and how long.</param>
    /// <param name="cancellation">Cancels the sending.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="HttpRequestException">Dev refused.</exception>
    Task<T> Write<T>(string path, string upload, long size, Func<long, int, CancellationToken, Task<ReadOnlyMemory<byte>>> read, CancellationToken cancellation = default)
        where T : class;

    /// <summary>Writes a file attached to what a job was asked, or a release file it is given, into a file.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="id">The file.</param>
    /// <param name="file">The file to write.</param>
    /// <param name="cancellation">Cancels the download.</param>
    /// <returns>A task that completes once the file is written.</returns>
    Task Download(string jobId, string id, string file, CancellationToken cancellation = default);

    /// <summary>Sends a file a job made.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="name">Its name or path.</param>
    /// <param name="file">The file.</param>
    /// <param name="cancellation">Cancels the upload.</param>
    /// <returns>A task that completes once Dev has it.</returns>
    Task Upload(string jobId, string name, string file, CancellationToken cancellation = default);

    /// <summary>Writes a file of a request for images into a file.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="name">The name, as <see cref="ImageFiles" /> gives it.</param>
    /// <param name="file">The file to write.</param>
    /// <param name="cancellation">Cancels the download.</param>
    /// <returns>A task that completes once the file is written.</returns>
    Task DownloadImage(string jobId, string requestId, string name, string file, CancellationToken cancellation = default);

    /// <summary>Sends a file of a request for images.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="name">The name, as <see cref="ImageFiles" /> gives it.</param>
    /// <param name="file">The file.</param>
    /// <param name="cancellation">Cancels the upload.</param>
    /// <returns>A task that completes once Dev has it.</returns>
    Task UploadImage(string jobId, string requestId, string name, string file, CancellationToken cancellation = default);

    /// <summary>Writes the content of an address of Dev into a file.</summary>
    /// <param name="url">The address, absolute or relative to Dev.</param>
    /// <param name="file">The file to write.</param>
    /// <param name="received">Told the bytes of each piece as it arrives.</param>
    /// <param name="cancellation">Cancels the download.</param>
    /// <returns>A task that completes once the file is written.</returns>
    Task Fetch(string url, string file, Action<int>? received = null, CancellationToken cancellation = default);

    /// <summary>Gives up what is held to be tried again, as the runner stops.</summary>
    void Release();
}

/// <inheritdoc />
/// <param name="http">Sends.</param>
/// <param name="url">The address of Dev.</param>
/// <param name="token">A registration's token or a run's ticket; empty for what needs none.</param>
internal sealed class DevClient(HttpClient http, string url, string token) : IDevClient
{
    private readonly Uri root = new(url.TrimEnd('/') + "/");

    private readonly TimeSpan proofWait = TimeSpan.FromSeconds(2);
    private readonly TimeSpan longestPause = TimeSpan.FromSeconds(15);
    private readonly int attempts = 4;
    private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private volatile Tuple<Uri, string>? direct;

    /// <summary>How long it waits before it first tries again; only tests set it.</summary>
    public TimeSpan FirstPause { get; init; } = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
        => request is ReportJob or FinishJob or GetSourceManifest or OfferFiles or MakeImages or DropImages or UseJournal
            ? Held(() => Ask(request, cancellation), cancellation)
            : Ask(request, cancellation);

    private async Task<TResponse> Ask<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        using HttpRequestMessage message = Message(HttpMethod.Post, DevRoutes.Runner + request.GetType().Name);
        message.Content = JsonContent.Create(request, request.GetType(), options: DevJson.Options);
        using HttpResponseMessage response = await http.SendAsync(message, cancellation);
        await Require(response, cancellation);
        return await response.Content.ReadFromJsonAsync<TResponse>(DevJson.Options, cancellation)
            ?? throw new HttpRequestException("Dev answered with nothing.");
    }

    /// <inheritdoc />
    public async Task<bool> Connect(int port, string host, string id, CancellationToken cancellation = default)
    {
        Uri local = new($"http://127.0.0.1:{port}/");
        if (token.Length == 0 || port is < 1 or > 65535)
        {
            return false;
        }

        string nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(proofWait);
        try
        {
            using HttpRequestMessage message = new(HttpMethod.Post, new Uri(local, DevRoutes.Runner + nameof(ProveServer)));
            message.Headers.Host = host;
            message.Content = JsonContent.Create(new ProveServer { Id = id, Nonce = nonce }, options: DevJson.Options);
            using HttpResponseMessage response = await http.SendAsync(message, limit.Token);
            if (!response.IsSuccessStatusCode || await response.Content.ReadFromJsonAsync<ServerProof>(DevJson.Options, limit.Token) is not { } proof)
            {
                return false;
            }

            string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            string expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(nonce)));
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(proof.Proof)))
            {
                return false;
            }

            direct = Tuple.Create(local, host);
            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or FormatException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task Read(string path, ReadOnlyMemory<byte>? request, long offset, Func<Stream, CancellationToken, Task> take, CancellationToken cancellation = default)
    {
        using HttpResponseMessage response = await Opened(path, request, offset, cancellation);
        if (offset > 0 && response.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new IOException("Dev did not go on from where it was cut off.");
        }

        await using Stream content = await response.Content.ReadAsStreamAsync(cancellation);
        await take(content, cancellation);
    }

    /// <inheritdoc />
    public Task Download(string jobId, string id, string file, CancellationToken cancellation = default)
        => ReadInto($"{DevRoutes.RunnerBlob}{Uri.EscapeDataString(jobId)}?id={Uri.EscapeDataString(id)}", file, cancellation);

    /// <inheritdoc />
    public Task DownloadImage(string jobId, string requestId, string name, string file, CancellationToken cancellation = default)
        => ReadInto(ImagePath(jobId, requestId, name), file, cancellation);

    /// <inheritdoc />
    public Task UploadImage(string jobId, string requestId, string name, string file, CancellationToken cancellation = default)
        => WriteFrom(ImagePath(jobId, requestId, name), file, cancellation);

    private string ImagePath(string jobId, string requestId, string name)
        => $"{DevRoutes.RunnerImage}{Uri.EscapeDataString(jobId)}/{Uri.EscapeDataString(requestId)}/{Uri.EscapeDataString(name)}";

    private async Task ReadInto(string path, string file, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await using FileStream target = File.Create(file);
        for (int attempt = 1; ; attempt++)
        {
            long had = target.Length;
            try
            {
                await Read(path, null, had, (content, token) => content.CopyToAsync(target, token), cancellation);
                return;
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException { StatusCode: null } && (target.Length > had || attempt < attempts))
            {
                target.Position = target.Length;
                await Task.Delay(FirstPause * attempt, cancellation);
            }
        }
    }

    /// <inheritdoc />
    public Task Upload(string jobId, string name, string file, CancellationToken cancellation = default)
        => WriteFrom($"{DevRoutes.RunnerUpload}{Uri.EscapeDataString(jobId)}?name={Uri.EscapeDataString(name)}", file, cancellation);

    private async Task WriteFrom(string path, string file, CancellationToken cancellation)
    {
        await using FileStream stream = File.OpenRead(file);
        if (stream.Length == 0)
        {
            using JsonDocument empty = await Held(() => Post(path, ReadOnlyMemory<byte>.Empty, cancellation), cancellation);
            return;
        }

        byte[] buffer = new byte[DevRoutes.PartSize];
        await Write<Done>(
            path,
            Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)),
            stream.Length,
            async (offset, length, token) =>
            {
                stream.Position = offset;
                await stream.ReadExactlyAsync(buffer.AsMemory(0, length), token);
                return buffer.AsMemory(0, length);
            },
            cancellation);
    }

    /// <inheritdoc />
    public async Task<T> Write<T>(string path, string upload, long size, Func<long, int, CancellationToken, Task<ReadOnlyMemory<byte>>> read, CancellationToken cancellation = default)
        where T : class
    {
        long offset = 0;
        int setbacks = 0;
        while (true)
        {
            // One that Dev has all of and did not answer for is asked about with nothing more.
            int length = (int)Math.Min(DevRoutes.PartSize, size - offset);
            ReadOnlyMemory<byte> part = length == 0 ? ReadOnlyMemory<byte>.Empty : await read(offset, length, cancellation);
            string address = $"{path}{(path.Contains('?', StringComparison.Ordinal) ? '&' : '?')}upload={upload}&offset={offset}&size={size}";
            using JsonDocument answer = await Held(() => Post(address, part, cancellation), cancellation);
            if (!answer.RootElement.TryGetProperty("received", out JsonElement received))
            {
                return answer.Deserialize<T>(DevJson.Options) ?? throw new HttpRequestException("Dev answered with nothing.");
            }

            long arrived = Math.Clamp(received.GetInt64(), 0, size);
            if (arrived <= offset && ++setbacks > 10)
            {
                throw new HttpRequestException("Dev keeps losing what was sent of the file.");
            }

            offset = arrived;
        }
    }

    // Straight from Dev where it is here; the public address serves the same, so the rest come that way when it fails.
    private async Task<HttpResponseMessage> Opened(string path, ReadOnlyMemory<byte>? request, long offset, CancellationToken cancellation)
    {
        async Task<HttpResponseMessage> Ask(HttpRequestMessage message)
        {
            using (message)
            {
                if (request is { } body)
                {
                    message.Content = new ReadOnlyMemoryContent(body);
                    message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                }

                if (offset > 0)
                {
                    message.Headers.Range = new RangeHeaderValue(offset, null);
                }

                HttpResponseMessage response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
                try
                {
                    await Require(response, cancellation);
                    return response;
                }
                catch
                {
                    response.Dispose();
                    throw;
                }
            }
        }

        HttpMethod method = request is null ? HttpMethod.Get : HttpMethod.Post;
        if (direct is var (local, host))
        {
            try
            {
                HttpRequestMessage message = new(method, new Uri(local, path));
                message.Headers.Host = host;
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                return await Ask(message);
            }
            catch (HttpRequestException)
            {
                direct = null;
            }
        }

        return await Held(() => Ask(Message(method, path)), cancellation);
    }

    // Says how much of the content has arrived, until it is whole.
    private async Task<JsonDocument> Post(string path, ReadOnlyMemory<byte> part, CancellationToken cancellation = default)
    {
        using HttpRequestMessage message = Message(HttpMethod.Post, path);
        using ReadOnlyMemoryContent content = new(part);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        message.Content = content;
        using HttpResponseMessage response = await http.SendAsync(message, cancellation);
        await Require(response, cancellation);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
    }

    /// <inheritdoc />
    public async Task Fetch(string url, string file, Action<int>? received = null, CancellationToken cancellation = default)
    {
        using HttpRequestMessage message = Message(HttpMethod.Get, url);
        await Save(message, file, received, cancellation);
    }

    /// <inheritdoc />
    public void Release()
        => released.TrySetResult();

    // Tries again while what failed is likely to pass.
    private async Task<T> Held<T>(Func<Task<T>> attempt, CancellationToken cancellation = default)
    {
        TimeSpan pause = FirstPause;
        int faults = 0;
        while (true)
        {
            try
            {
                return await attempt();
            }
            catch (Exception exception) when (!cancellation.IsCancellationRequested && !released.Task.IsCompleted && (IsPassing(exception) || (exception is HttpRequestException { StatusCode: HttpStatusCode.InternalServerError } && ++faults < attempts)))
            {
                await Task.WhenAny(Task.Delay(pause, cancellation), released.Task);
                cancellation.ThrowIfCancellationRequested();
                pause = pause * 2 < longestPause ? pause * 2 : longestPause;
            }
        }
    }

    // No answer at all, or one from what stands in front while Dev is away.
    private bool IsPassing(Exception exception)
        => exception is OperationCanceledException
            || (exception is HttpRequestException { StatusCode: var status } && (status is null or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout || (int)status is >= 520 and <= 530));

    private async Task Save(HttpRequestMessage message, string file, Action<int>? received, CancellationToken cancellation)
    {
        using HttpResponseMessage response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        await Require(response, cancellation);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await using FileStream stream = File.Create(file);
        await using Stream content = await response.Content.ReadAsStreamAsync(cancellation);
        byte[] buffer = new byte[81920];
        for (int read; (read = await content.ReadAsync(buffer, cancellation)) > 0;)
        {
            await stream.WriteAsync(buffer.AsMemory(0, read), cancellation);
            received?.Invoke(read);
        }
    }

    private HttpRequestMessage Message(HttpMethod method, string url)
    {
        Uri address = new(root, url);
        HttpRequestMessage message = new(method, address);

        // The token is for Dev alone, wherever an address it gave may lead.
        if (address.Authority == root.Authority && token.Length > 0)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return message;
    }

    private async Task Require(HttpResponseMessage response, CancellationToken cancellation)
    {
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync(cancellation);
            throw new HttpRequestException($"Dev refused ({(int)response.StatusCode}): {Reason(body)}", null, response.StatusCode);
        }
    }

    // Dev says why in an "error" property, which reads better than the whole answer.
    private string Reason(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out JsonElement error) && error.ValueKind == JsonValueKind.String)
            {
                return error.GetString()!;
            }
        }
        catch (JsonException)
        {
        }

        return body.Length > 300 ? body[..300] : body;
    }
}
