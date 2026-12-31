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
internal sealed class AccessService(IRoleStore roles) : IAccessService
{
    /// <inheritdoc />
    public async Task<Access> For(string userId, CancellationToken cancellation = default)
        => new() { Held = await roles.Held(userId, cancellation) };
}
