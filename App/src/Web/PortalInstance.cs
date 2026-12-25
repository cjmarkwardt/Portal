namespace Markwardt.Portal;

/// <summary>
/// Tells one running portal from another.
/// </summary>
internal sealed record PortalInstance
{
    /// <summary>Gets the identifier of this run.</summary>
    public string Id { get; } = Guid.NewGuid().ToString("N");
}
