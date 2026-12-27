namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The signed-in user.
/// </summary>
public sealed record Me
{
    /// <summary>The portal user's identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name, or the email address when there is none.</summary>
    public required string Name { get; init; }

    /// <summary>The email address.</summary>
    public required string Email { get; init; }

    /// <summary>Whether a portal admin verified the account.</summary>
    public bool IsVerified { get; init; } = false;

    /// <summary>Whether the user is a portal admin.</summary>
    public bool IsPortalAdmin { get; init; } = false;
}
