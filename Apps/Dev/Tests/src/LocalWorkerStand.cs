namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner's local worker that runs in this process, reached over its socket.</summary>
internal sealed class LocalWorkerStand : ILocalWorker
{
    private readonly HttpClient http;
    private readonly WorkerCalls calls;

    /// <summary>Creates one.</summary>
    /// <param name="socket">The worker's socket.</param>
    public LocalWorkerStand(string socket)
    {
        http = new(new SocketsHttpHandler
        {
            ConnectCallback = async (_, token) =>
            {
                System.Net.Sockets.Socket connection = new(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
                await connection.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(socket), token);
                return new System.Net.Sockets.NetworkStream(connection, true);
            },
        })
        { BaseAddress = new Uri("http://worker/"), Timeout = Timeout.InfiniteTimeSpan };
        calls = new(_ => Task.FromResult(http));
    }

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
        => calls.Send(request, cancellation);

    public Task Give(string path, object about, Stream content, CancellationToken cancellation = default)
        => calls.Give(path, about, content, cancellation);

    public Task<ReadOnlyMemory<byte>> Read(ReadPart request, CancellationToken cancellation = default)
        => calls.Read(request, cancellation);

    public ValueTask DisposeAsync()
    {
        http.Dispose();
        return ValueTask.CompletedTask;
    }
}
