namespace Markwardt.Portal;

/// <summary>
/// A signed-in browser: of the portal, or of one app under such a portal session.
/// </summary>
internal sealed record Session
{
    /// <summary>Gets the stored identifier, the hash of the cookie value.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the user.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets the portal session an app session hangs on, which ends it when it ends.</summary>
    public string? Parent { get; init; }

    /// <summary>Gets the app an app session is for.</summary>
    public string? AppId { get; init; }

    /// <summary>Gets when the browser was last given the cookie.</summary>
    public DateTimeOffset Renewed { get; init; }

    /// <summary>Gets the portal session this belongs to.</summary>
    public string RootId => Parent ?? Id;
}
