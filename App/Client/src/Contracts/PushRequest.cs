namespace Markwardt.Portal.Api;

/// <summary>
/// The push subscription of a browser.
/// </summary>
public sealed record PushRequest
{
    /// <summary>Gets the address at its push service.</summary>
    public string Endpoint { get; init; } = string.Empty;

    /// <summary>Gets its key.</summary>
    public string P256dh { get; init; } = string.Empty;

    /// <summary>Gets its secret.</summary>
    public string Auth { get; init; } = string.Empty;
}
