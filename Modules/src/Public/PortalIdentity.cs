namespace Markwardt.Portal.Modules;

/// <summary>
/// What the portal tells a module about a request.
/// </summary>
public sealed record PortalIdentity
{
    /// <summary>Gets the signed-in user, or <see langword="null" /> for a visitor on a public path.</summary>
    public PortalUser? User { get; init; }

    /// <summary>Gets the address of the portal.</summary>
    public required string PortalUrl { get; init; }

    /// <summary>Gets the address of the app.</summary>
    public required string AppUrl { get; init; }

    /// <summary>Gets the apps the user can open.</summary>
    public IReadOnlyList<PortalAppLink> Apps { get; init; } = [];

    /// <summary>Gets the sign-in the request came with, opaque, or <see langword="null" /> for a visitor.</summary>
    public string? SessionId { get; init; }
}
