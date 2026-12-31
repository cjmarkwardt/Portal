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

    /// <summary>Writes the content of one of a job's files into a file.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="sha256">The content's checksum.</param>
    /// <param name="file">The file to write.</param>
    /// <param name="received">Told the bytes of each piece as it arrives.</param>
    /// <param name="cancellation">Cancels the download.</param>
    /// <returns>A task that completes once the file is written.</returns>
    Task Download(string jobId, string sha256, string file, Action<int>? received = null, CancellationToken cancellation = default);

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
    private readonly TimeSpan firstPause = TimeSpan.FromSeconds(1);
    private readonly TimeSpan longestPause = TimeSpan.FromSeconds(15);
    private readonly TimeSpan patience = TimeSpan.FromHours(12);
    private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private volatile Tuple<Uri, string>? direct;

    /// <inheritdoc />
    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
        => request is ReportJob or FinishJob or GetSourceManifest or MakeImage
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
    public async Task Download(string jobId, string sha256, string file, Action<int>? received = null, CancellationToken cancellation = default)
    {
        string path = $"{DevRoutes.RunnerBlob}{Uri.EscapeDataString(jobId)}?sha256={Uri.EscapeDataString(sha256)}";
        if (direct is var (local, host))
        {
            long arrived = 0;
            try
            {
                using HttpRequestMessage message = new(HttpMethod.Get, new Uri(local, path));
                message.Headers.Host = host;
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                await Save(
                    message,
                    file,
                    bytes =>
                    {
                        arrived += bytes;
                        received?.Invoke(bytes);
                    },
                    cancellation);
                return;
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException)
            {
                // The public address serves the same, so the rest come that way.
                direct = null;
                received?.Invoke((int)-arrived);
            }
        }

        long held = 0;
        await Held(
            async () =>
            {
                // What arrived of a try that failed is counted out again.
                received?.Invoke((int)-held);
                held = 0;
                await Fetch(
                    path,
                    file,
                    bytes =>
                    {
                        held += bytes;
                        received?.Invoke(bytes);
                    },
                    cancellation);
                return true;
            },
            cancellation);
    }

    /// <inheritdoc />
    public async Task Upload(string jobId, string name, string file, CancellationToken cancellation = default)
    {
        string path = $"{DevRoutes.RunnerUpload}{Uri.EscapeDataString(jobId)}?name={Uri.EscapeDataString(name)}";
        long size = new FileInfo(file).Length;
        if (size <= DevRoutes.PartSize || !await PutParts(path, file, size, cancellation))
        {
            await Held(() => Put(path, file, cancellation), cancellation);
        }
    }

    private async Task<bool> Put(string path, string file, CancellationToken cancellation = default)
    {
        await using FileStream stream = File.OpenRead(file);
        using StreamContent content = new(stream);
        await Post(path, content, cancellation);
        return true;
    }

    // False where the Dev asked takes only whole files, as one does that an update was rolled back to.
    private async Task<bool> PutParts(string path, string file, long size, CancellationToken cancellation = default)
    {
        string upload = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        byte[] buffer = new byte[DevRoutes.PartSize];
        await using FileStream stream = File.OpenRead(file);
        long offset = 0;
        int setbacks = 0;
        while (true)
        {
            int count = (int)Math.Min(buffer.Length, size - offset);
            stream.Position = offset;
            await stream.ReadExactlyAsync(buffer.AsMemory(0, count), cancellation);
            long? received = await Held(
                async () =>
                {
                    using ReadOnlyMemoryContent content = new(buffer.AsMemory(0, count));
                    return await Post($"{path}&upload={upload}&offset={offset}&size={size}", content, cancellation);
                },
                cancellation);
            if (received is not { } arrived)
            {
                return offset + count == size;
            }

            if (arrived <= offset && ++setbacks > 10)
            {
                throw new HttpRequestException("Dev keeps losing what was sent of the file.");
            }

            offset = Math.Clamp(arrived, 0, size);
        }
    }

    // How much of the file has arrived, where the answer says that it is not whole yet.
    private async Task<long?> Post(string path, HttpContent content, CancellationToken cancellation = default)
    {
        using HttpRequestMessage message = Message(HttpMethod.Post, path);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        message.Content = content;
        using HttpResponseMessage response = await http.SendAsync(message, cancellation);
        await Require(response, cancellation);
        using JsonDocument answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
        return answer.RootElement.ValueKind == JsonValueKind.Object && answer.RootElement.TryGetProperty("received", out JsonElement received) ? received.GetInt64() : null;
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
        TimeSpan pause = firstPause;
        long started = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return await attempt();
            }
            catch (HttpRequestException exception) when (IsPassing(exception.StatusCode) && !released.Task.IsCompleted && Stopwatch.GetElapsedTime(started) < patience)
            {
                await Task.WhenAny(Task.Delay(pause, cancellation), released.Task);
                cancellation.ThrowIfCancellationRequested();
                pause = pause * 2 < longestPause ? pause * 2 : longestPause;
            }
        }
    }

    // No answer at all, or one from what stands in front while Dev is away.
    private bool IsPassing(HttpStatusCode? status)
        => status is null or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout || (int)status is >= 520 and <= 524;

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
