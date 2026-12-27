namespace Markwardt.Portal.Api;

/// <summary>
/// An administrator adding a user.
/// </summary>
public sealed record UserInviteRequest
{
    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the roles.</summary>
    public IReadOnlyList<long> Roles { get; init; } = [];
}
