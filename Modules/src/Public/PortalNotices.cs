namespace Markwardt.Portal.Modules;

/// <summary>
/// The portal's notices, which a module sends and takes back. The portal decides who gets one by the kinds each user
/// has on, what they have on screen and whether they may still open the module, and pushes it to their browsers.
/// </summary>
public interface IPortalNotices
{
    /// <summary>Tells users something. Nothing is told to whoever caused it unless they are among them.</summary>
    /// <param name="notice">What to tell.</param>
    /// <param name="userIds">Whom to tell.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once noted.</returns>
    /// <exception cref="ArgumentException">The manifest does not declare its kind.</exception>
    Task Send(PortalNotice notice, IReadOnlyCollection<string> userIds, CancellationToken cancellation = default);

    /// <summary>Takes back the module's notices that match all that is given, of which a thing or a scope is one.</summary>
    /// <param name="thing">What they are about.</param>
    /// <param name="scope">What they belong to.</param>
    /// <param name="userId">Whose; everyone's when not given.</param>
    /// <param name="kind">Of which kind; of any when not given.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once withdrawn.</returns>
    /// <exception cref="ArgumentException">Neither a thing nor a scope is given.</exception>
    Task Withdraw(string? thing = null, string? scope = null, string? userId = null, string? kind = null, CancellationToken cancellation = default);
}
