namespace Markwardt.Portal.Modules;

/// <summary>
/// The sign-ins of the portal.
/// </summary>
public interface IPortalSessions
{
    /// <summary>Gets whether the sign-in a request came with still stands, such as before sending a push notification to its browser.</summary>
    /// <param name="sessionId">The <see cref="PortalIdentity.SessionId" /> of a request.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Whether it has not been signed out or ended.</returns>
    Task<bool> IsSignedIn(string sessionId, CancellationToken cancellation = default);
}
