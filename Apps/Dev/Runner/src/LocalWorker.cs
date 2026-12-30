namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The worker run on this computer for its local engines: the same program the server runs, asked over a socket.
/// </summary>
internal interface ILocalWorker : IAsyncDisposable
{
    /// <summary>Sends a request, starting the worker when it is not running.</summary>
    /// <typeparam name="TResponse">What it is answered with.</typeparam>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The answer.</returns>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="dotnet">Gives the SDK.</param>
internal sealed class LocalWorker(RunnerPaths paths, IDotnet dotnet) : ILocalWorker
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private Process? process;

    private HttpClient? http;

    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        HttpClient client = await Start(cancellation);
        using HttpResponseMessage response = await client.PostAsync(WorkerEnvironment.Rpc + request.GetType().Name, JsonContent.Create(request, request.GetType(), options: DevJson.Options), cancellation);
        if (!response.IsSuccessStatusCode)
        {
            throw new IOException($"The local worker failed: {await response.Content.ReadAsStringAsync(cancellation)}");
        }

        return await response.Content.ReadFromJsonAsync<TResponse>(DevJson.Options, cancellation)
            ?? throw new IOException("The local worker answered with nothing.");
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        http?.Dispose();
        if (process is { HasExited: false })
        {
            process.Kill(true);
            await process.WaitForExitAsync();
        }

        process?.Dispose();
    }

    private async Task<HttpClient> Start(CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            if (process is { HasExited: false } && http is not null)
            {
                return http;
            }

            Directory.CreateDirectory(paths.Worker);
            string socket = Path.Combine(paths.Worker, "worker.sock");

            // A Unix socket's path has a small limit, which a deep home folder passes.
            if (socket.Length > 100)
            {
                socket = Path.Combine(Path.GetTempPath(), $"dev-runner-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(paths.Root)))[..12]}.sock");
            }

            File.Delete(socket);
            ProcessStartInfo start = new(await dotnet.Sdk(cancellation), [Path.Combine(AppContext.BaseDirectory, "Markwardt.Portal.Dev.Worker.dll")]);
            start.Environment[WorkerEnvironment.Socket] = socket;
            start.Environment[WorkerEnvironment.Data] = paths.Worker;
            start.Environment[WorkerEnvironment.Runner] = "1";
            process = Process.Start(start)!;
            http?.Dispose();
            http = new HttpClient(new SocketsHttpHandler
            {
                ConnectCallback = async (_, token) =>
                {
                    Socket connection = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    await connection.ConnectAsync(new UnixDomainSocketEndPoint(socket), token);
                    return new NetworkStream(connection, true);
                },
            })
            { BaseAddress = new Uri("http://worker/"), Timeout = TimeSpan.FromMinutes(30) };
            for (int attempt = 0; attempt < 300 && !File.Exists(socket); attempt++)
            {
                if (process.HasExited)
                {
                    throw new IOException("The local worker did not start.");
                }

                await Task.Delay(100, cancellation);
            }

            return http;
        }
        finally
        {
            gate.Release();
        }
    }
}
