namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A proxy of this computer that tunnels only to the internet, for programs that connect by themselves: whatever they
/// are redirected or pointed to goes through the same check.
/// </summary>
internal interface IGuardedProxy : IAsyncDisposable
{
    /// <summary>Gets where it listens.</summary>
    Uri Address { get; }

    /// <summary>Starts proxies.</summary>
    public interface IFactory
    {
        /// <summary>Starts one.</summary>
        /// <returns>The proxy, which stops when disposed.</returns>
        IGuardedProxy Create();
    }

    /// <inheritdoc />
    /// <param name="network">Connects to the internet.</param>
    public sealed class Factory(IPublicNetwork network) : IFactory
    {
        /// <inheritdoc />
        public IGuardedProxy Create()
            => new GuardedProxy(network);
    }
}

/// <inheritdoc />
internal sealed class GuardedProxy : IGuardedProxy
{
    private readonly int headLimit = 8192;

    private readonly IPublicNetwork network;

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);

    private readonly CancellationTokenSource stopping = new();

    private readonly Task accepting;

    /// <summary>Starts listening.</summary>
    /// <param name="network">Connects to the internet.</param>
    public GuardedProxy(IPublicNetwork network)
    {
        this.network = network;
        listener.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        accepting = Accept(stopping.Token);
    }

    /// <inheritdoc />
    public Uri Address { get; }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        await accepting;
        listener.Dispose();
        stopping.Dispose();
    }

    private async Task Accept(CancellationToken cancellation = default)
    {
        List<Task> serving = [];

        try
        {
            while (true)
            {
                Socket client = await listener.AcceptSocketAsync(cancellation);
                serving.RemoveAll(task => task.IsCompleted);
                serving.Add(Serve(client, cancellation));
            }
        }
        catch (OperationCanceledException)
        {
        }

        await Task.WhenAll(serving);
    }

    private async Task Serve(Socket client, CancellationToken cancellation)
    {
        try
        {
            await using NetworkStream from = new(client, true);

            if (await Head(from, cancellation) is not ["CONNECT", string target, ..] || !Uri.TryCreate($"https://{target}", UriKind.Absolute, out Uri? wanted))
            {
                await Answer(from, "405 Method Not Allowed", cancellation);
                return;
            }

            Socket connected;

            try
            {
                connected = await network.Connect(wanted.Host, wanted.Port, cancellation);
            }
            catch (WorkerException)
            {
                await Answer(from, "403 Forbidden", cancellation);
                return;
            }
            catch (SocketException)
            {
                await Answer(from, "502 Bad Gateway", cancellation);
                return;
            }

            await using NetworkStream to = new(connected, true);
            await Answer(from, "200 Connection Established", cancellation);
            using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            Task there = from.CopyToAsync(to, ended.Token);
            Task back = to.CopyToAsync(from, ended.Token);
            await Task.WhenAny(there, back);
            await ended.CancelAsync();
            await Task.WhenAll(there, back).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException)
        {
            // The program sees its connection end, and says so.
        }
    }

    private async Task<string[]> Head(Stream stream, CancellationToken cancellation)
    {
        StringBuilder head = new();
        byte[] next = new byte[1];

        // A byte at a time, so that nothing of what follows is taken.
        while (head.Length < headLimit && await stream.ReadAsync(next, cancellation) == 1)
        {
            head.Append((char)next[0]);

            if (next[0] == '\n' && head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                return head.ToString().Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            }
        }

        return [];
    }

    private ValueTask Answer(Stream stream, string status, CancellationToken cancellation)
        => stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n\r\n"), cancellation);
}
