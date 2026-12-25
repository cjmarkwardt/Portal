namespace Markwardt.Portal;

/// <summary>
/// The requests being forwarded right now, so that a lost right also ends what is already open, such as a WebSocket.
/// </summary>
internal interface IConnectionRegistry
{
    /// <summary>Records a forwarded request until the result is disposed.</summary>
    IDisposable Register(string userId, string sessionId, Action abort);

    /// <summary>Ends the requests of a user, except those of one portal session.</summary>
    void RevokeUser(string userId, string? exceptSession = null);

    /// <summary>Ends the requests of one portal session.</summary>
    void RevokeSession(string sessionId);
}

/// <inheritdoc />
internal sealed class ConnectionRegistry : IConnectionRegistry
{
    private readonly ConcurrentDictionary<long, Connection> connections = new();

    private long last;

    /// <inheritdoc />
    public IDisposable Register(string userId, string sessionId, Action abort)
    {
        long id = Interlocked.Increment(ref last);
        connections[id] = new Connection(userId, sessionId, abort);
        return new Registration(connections, id);
    }

    /// <inheritdoc />
    public void RevokeUser(string userId, string? exceptSession = null)
        => Abort(connection => connection.UserId == userId && connection.SessionId != exceptSession);

    /// <inheritdoc />
    public void RevokeSession(string sessionId)
        => Abort(connection => connection.SessionId == sessionId);

    private void Abort(Func<Connection, bool> matches)
    {
        foreach ((long id, Connection connection) in connections)
        {
            if (matches(connection) && connections.TryRemove(id, out _))
            {
                connection.Abort();
            }
        }
    }

    private sealed record Connection(string UserId, string SessionId, Action Abort);

    private sealed class Registration(ConcurrentDictionary<long, Connection> connections, long id) : IDisposable
    {
        public void Dispose()
            => connections.TryRemove(id, out _);
    }
}
