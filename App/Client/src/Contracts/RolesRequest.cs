namespace Markwardt.Portal.Api;

/// <summary>
/// The roles of a user.
/// </summary>
public sealed record RolesRequest
{
    /// <summary>Gets the roles.</summary>
    public IReadOnlyList<long> Roles { get; init; } = [];
}
