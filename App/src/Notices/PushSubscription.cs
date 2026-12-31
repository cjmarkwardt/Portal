namespace Markwardt.Portal;

/// <summary>
/// A browser that is told of new notices and messages.
/// </summary>
internal sealed record PushSubscription
{
    /// <summary>Gets the identifier, which is of its address.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the address of the browser at its push service.</summary>
    public required string Endpoint { get; init; }

    /// <summary>Gets the browser's key.</summary>
    public required string P256dh { get; init; }

    /// <summary>Gets the browser's secret.</summary>
    public required string Auth { get; init; }

    /// <summary>Gets the login it was turned on in, of which a browser has one at every address.</summary>
    public string Session { get; init; } = string.Empty;

    /// <summary>Gets the name of the address of the portal it was turned on at.</summary>
    public string Host { get; init; } = string.Empty;
}
