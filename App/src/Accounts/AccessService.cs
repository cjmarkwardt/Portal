namespace Markwardt.Portal;

/// <summary>
/// Looks up what users may do.
/// </summary>
internal interface IAccessService
{
    /// <summary>Reads what a user's roles grant now.</summary>
    Task<Access> For(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AccessService(IUserStore users, IRoleStore roles) : IAccessService
{
    /// <inheritdoc />
    public async Task<Access> For(string userId, CancellationToken cancellation = default)
    {
        IReadOnlyList<Role> held = await users.Roles(userId, cancellation);
        return new Access
        {
            Roles = [.. held.Select(role => role.Name)],
            IsAdmin = held.Any(role => role.IsAdmin),
            Grants = [.. await roles.UserGrants(userId, cancellation)],
        };
    }
}
