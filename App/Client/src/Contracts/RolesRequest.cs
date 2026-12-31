namespace Markwardt.Portal.Api;

/// <summary>
/// The roles an account is to hold.
/// </summary>
public sealed record RolesRequest
{
    /// <summary>Gets the roles.</summary>
    public IReadOnlyList<HeldRoleView> Roles { get; init; } = [];
}
