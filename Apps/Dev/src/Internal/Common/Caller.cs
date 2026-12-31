namespace Markwardt.Portal.Dev;

/// <summary>Who a request is from.</summary>
internal sealed record Caller
{
    /// <summary>The signed-in user, or null for a visitor.</summary>
    public PortalUser? User { get; init; }

    /// <summary>The module's address.</summary>
    public required string AppUrl { get; init; }

    /// <summary>The portal's address.</summary>
    public required string PortalUrl { get; init; }

    /// <summary>The modules for the header.</summary>
    public IReadOnlyList<PortalAppLink> Apps { get; init; } = [];

    /// <summary>The lower role the browser says the user has taken on.</summary>
    public Assumption? Assumption { get; init; }

    /// <summary>The address the request is from, or null where it is this computer's own, which is never refused.</summary>
    public string? Address { get; init; }

    /// <summary>The user's identifier, or null for a visitor.</summary>
    /// <summary>Gets the portal sign-in the request came with, or <see langword="null" /> for a visitor.</summary>
    public string? SessionId { get; init; }

    public string? Id => User?.Id;

    /// <summary>The user, refusing visitors.</summary>
    /// <returns>The user.</returns>
    /// <exception cref="DevException">A visitor asked.</exception>
    public PortalUser Require()
        => User ?? throw DevException.Forbidden("Sign in first.");
}
