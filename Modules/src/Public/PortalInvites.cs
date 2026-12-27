namespace Markwardt.Portal.Modules;

/// <summary>
/// Invite links of the portal that bring people to a module: following one, a visitor makes an account, or a signed-in
/// user accepts it, and the module learns who did.
/// </summary>
public interface IPortalInvites
{
    /// <summary>
    /// Makes an invite link.
    /// </summary>
    /// <param name="options">Who it lets in and for how long.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The invite with its address.</returns>
    Task<PortalInvite> Create(PortalInviteOptions options, CancellationToken cancellation = default);

    /// <summary>
    /// Lists this module's invites with who has joined by each.
    /// </summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The invites, newest first, the revoked ones left out.</returns>
    Task<IReadOnlyList<PortalInvite>> List(CancellationToken cancellation = default);

    /// <summary>
    /// Revokes an invite, so that nobody else can use it.
    /// </summary>
    /// <param name="id">The invite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it no longer works.</returns>
    Task Revoke(string id, CancellationToken cancellation = default);
}
