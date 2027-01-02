namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The worker run on this computer for its local engines: the same program the server runs, asked over a socket.
/// </summary>
internal interface ILocalWorker : IWorkerCalls, IAsyncDisposable;

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="dotnet">Gives the SDK.</param>
internal sealed class LocalWorker(RunnerPaths paths, IDotnet dotnet) : ILocalWorker
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private Process? process;

    private bool hasStarted;

    private HttpClient? http;

    private WorkerCalls Calls => field ??= new(Start);

    /// <inheritdoc />
    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
        => Calls.Send(request, cancellation);

    /// <inheritdoc />
    public Task Give(string path, object about, Stream content, CancellationToken cancellation = default)
        => Calls.Give(path, about, content, cancellation);

    /// <inheritdoc />
    public Task<ReadOnlyMemory<byte>> Read(ReadPart request, CancellationToken cancellation = default)
        => Calls.Read(request, cancellation);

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

            // Jobs of an earlier run of this runner are handed out anew by Dev, while one that only lost its worker follows them still.
            if (!hasStarted)
            {
                start.Environment[WorkerEnvironment.Fresh] = "1";
            }

            process?.Dispose();
            process = Process.Start(start)!;
            hasStarted = true;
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
            // A large product takes as long as it takes, and one that has ended closes the connection.
            { BaseAddress = new Uri("http://worker/"), Timeout = Timeout.InfiniteTimeSpan };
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
