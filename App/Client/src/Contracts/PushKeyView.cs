namespace Markwardt.Portal.Api;

/// <summary>
/// What a browser subscribes to push with.
/// </summary>
public sealed record PushKeyView
{
    /// <summary>Gets the public key of the portal.</summary>
    public required string Key { get; init; }
}
