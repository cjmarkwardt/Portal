namespace Markwardt.Portal;

/// <summary>
/// A browser that is told of new messages.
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
}
