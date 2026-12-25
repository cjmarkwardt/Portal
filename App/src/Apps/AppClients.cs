namespace Markwardt.Portal;

/// <summary>
/// Connections to the apps over their sockets.
/// </summary>
internal interface IAppClients
{
    /// <summary>Gets the client of an app.</summary>
    HttpMessageInvoker Get(string id);

    /// <summary>Drops the connections of an app, after it was started again.</summary>
    void Reset(string id);
}

/// <inheritdoc />
internal sealed class AppClients(IAppFolders folders) : IAppClients, IDisposable
{
    private readonly ConcurrentDictionary<string, HttpMessageInvoker> clients = new();

    /// <inheritdoc />
    public HttpMessageInvoker Get(string id)
        => clients.GetOrAdd(id, key => new HttpMessageInvoker(Handler(folders.Socket(key))));

    /// <inheritdoc />
    public void Reset(string id)
    {
        // Not disposed: requests still using it finish or fail by themselves.
        clients.TryRemove(id, out _);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (HttpMessageInvoker client in clients.Values)
        {
            client.Dispose();
        }
    }

    private SocketsHttpHandler Handler(string socketPath)
        => new()
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
            ActivityHeadersPropagator = null,
            ConnectCallback = async (_, cancellation) =>
            {
                Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), cancellation);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
}
