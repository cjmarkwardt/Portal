namespace Markwardt.Portal.Modules;

/// <summary>
/// The directory of portal users.
/// </summary>
public interface IPortalUsers
{
    /// <summary>
    /// Lists every active user: confirmed, able to sign in and not disabled.
    /// </summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The users, with the permissions they have in this app.</returns>
    Task<IReadOnlyList<PortalUser>> List(CancellationToken cancellation = default);

    /// <summary>
    /// Looks up one user.
    /// </summary>
    /// <param name="id">The identifier of the user.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The user, or <see langword="null" /> when there is no such account. A disabled or unconfirmed one is returned
    /// too, with no roles or permissions.</returns>
    Task<PortalUser?> Get(string id, CancellationToken cancellation = default);
}
