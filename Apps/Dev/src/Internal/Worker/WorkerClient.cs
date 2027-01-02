namespace Markwardt.Portal.Dev;

/// <summary>Sends requests to the worker over its Unix socket.</summary>
internal interface IWorkerClient
{
    /// <summary>Sends a request and reads the answer.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="DevException">With status 503 when the worker cannot be reached, otherwise what it refused with.</exception>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default);

    /// <summary>Gets the content of one file of a listing, as it comes.</summary>
    /// <param name="request">Which content.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The content, to dispose.</returns>
    Task<Stream> Read(ReadSource request, CancellationToken cancellation = default);

    /// <summary>Gets a whole file of a state, as it comes.</summary>
    /// <param name="request">Which file.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The content, to dispose.</returns>
    Task<Stream> Download(ReadTreeFile request, CancellationToken cancellation = default);

    /// <summary>Gets a zip of a state, as it is made.</summary>
    /// <param name="request">Which state.</param>
    /// <param name="cancellation">Cancels the request, which stops making it.</param>
    /// <returns>The zip, to dispose.</returns>
    Task<Stream> Zip(ZipTree request, CancellationToken cancellation = default);

    /// <summary>Has git answer a clone or fetch, giving the answer as it comes.</summary>
    /// <param name="view">What is served.</param>
    /// <param name="request">What git sent, or null to be told the refs.</param>
    /// <param name="cancellation">Cancels the request, which stops git.</param>
    /// <returns>The answer, to dispose.</returns>
    Task<Stream> Serve(GitView view, Stream? request, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IWorkerClient" />
/// <param name="portal">The portal, which says where the socket is.</param>
internal sealed class WorkerClient([FromKeyedServices(DevModule.Key)] IPortal portal) : IWorkerClient, IDisposable
{
    private HttpClient? client;

    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        string socket = portal.WorkerSocket ?? throw new DevException("The Dev worker is not running.", 503);
        client ??= Connect(socket);
        string name = request.GetType().Name;
        using StringContent content = new(JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), Encoding.UTF8, "application/json");
        try
        {
            using HttpResponseMessage response = await client.PostAsync($"http://worker/{WorkerEnvironment.Rpc}{name}", content, cancellation);
            string body = await response.Content.ReadAsStringAsync(cancellation);
            return response.IsSuccessStatusCode
                ? JsonSerializer.Deserialize<TResponse>(body, DevJson.Options) ?? throw new DevException("The Dev worker answered with nothing.")
                : throw new DevException(Error(body) ?? $"The Dev worker failed with status {(int)response.StatusCode}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or SocketException or IOException or JsonException)
        {
            throw new DevException("The Dev worker cannot be reached. Try again shortly.", 503);
        }
    }

    /// <inheritdoc />
    public Task<Stream> Read(ReadSource request, CancellationToken cancellation = default)
        => Stream(WorkerEnvironment.Source, request, () => DevException.Missing("The file"), cancellation);

    /// <inheritdoc />
    public Task<Stream> Download(ReadTreeFile request, CancellationToken cancellation = default)
        => Stream(WorkerEnvironment.File, request, () => DevException.Missing("The file"), cancellation);

    /// <inheritdoc />
    public Task<Stream> Zip(ZipTree request, CancellationToken cancellation = default)
        => Stream(WorkerEnvironment.Zip, request, () => new DevException("The files cannot be read just now.", 503), cancellation);

    /// <inheritdoc />
    public async Task<Stream> Serve(GitView view, Stream? request, CancellationToken cancellation = default)
    {
        string socket = portal.WorkerSocket ?? throw new DevException("The Dev worker is not running.", 503);
        client ??= Connect(socket);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(view, DevJson.Options);
        using HttpRequestMessage message = new(HttpMethod.Post, $"http://worker/{(request is null ? WorkerEnvironment.GitRefs : WorkerEnvironment.GitUpload)}")
        {
            Content = request is null ? new ByteArrayContent(json) { Headers = { ContentType = new("application/json") } } : new Framed(json, request)
        };

        try
        {
            HttpResponseMessage response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);

            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                throw new DevException("The repository cannot be read just now.", 503);
            }

            return await response.Content.ReadAsStreamAsync(cancellation);
        }
        catch (Exception exception) when (exception is HttpRequestException or SocketException or IOException)
        {
            throw new DevException("The Dev worker cannot be reached. Try again shortly.", 503);
        }
    }

    /// <inheritdoc />
    public void Dispose()
        => client?.Dispose();

    // Gives what a path answers with as it comes.
    private async Task<Stream> Stream<T>(string path, T request, Func<DevException> refused, CancellationToken cancellation = default)
    {
        string socket = portal.WorkerSocket ?? throw new DevException("The Dev worker is not running.", 503);
        client ??= Connect(socket);
        using HttpRequestMessage message = new(HttpMethod.Post, $"http://worker/{path}")
        {
            Content = new StringContent(JsonSerializer.Serialize(request, DevJson.Options), Encoding.UTF8, "application/json")
        };

        try
        {
            HttpResponseMessage response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);

            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                throw refused();
            }

            // Disposing the stream lets go of the connection.
            return await response.Content.ReadAsStreamAsync(cancellation);
        }
        catch (Exception exception) when (exception is HttpRequestException or SocketException or IOException)
        {
            throw new DevException("The Dev worker cannot be reached. Try again shortly.", 503);
        }
    }

    private string? Error(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            return document.RootElement.GetProperty("error").GetString();
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private HttpClient Connect(string socket)
        => new(new SocketsHttpHandler
        {
            // An answer given up on closes its connection, which stops what makes it, rather than being read to its end.
            MaxResponseDrainSize = 0,
            ConnectCallback = async (_, cancellation) =>
            {
                Socket connection = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await connection.ConnectAsync(new UnixDomainSocketEndPoint(socket), cancellation);
                    return new NetworkStream(connection, true);
                }
                catch
                {
                    connection.Dispose();
                    throw;
                }
            },
        })
        {
            // Long polls and setting isolation up take as long as they take.
            Timeout = Timeout.InfiniteTimeSpan,
        };

    // What is served, its length ahead of it, then what git sent as it comes.
    private sealed class Framed(byte[] view, Stream request) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellation)
        {
            byte[] length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, view.Length);
            await stream.WriteAsync(length, cancellation);
            await stream.WriteAsync(view, cancellation);
            await request.CopyToAsync(stream, cancellation);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
