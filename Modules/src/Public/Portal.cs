namespace Markwardt.Portal.Modules;

/// <summary>
/// The services the portal offers an app. Registered by <c>AddPortal</c>.
/// </summary>
public interface IPortal
{
    /// <summary>Gets the directory of portal users.</summary>
    IPortalUsers Users { get; }

    /// <summary>Gets the sending of mail.</summary>
    IPortalMail Mail { get; }

    /// <summary>Gets the folder for the app's data, which updates never replace.</summary>
    string DataFolder { get; }

    /// <summary>
    /// Looks up the app's own name and addresses.
    /// </summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The details.</returns>
    Task<PortalAppDetails> App(CancellationToken cancellation = default);
}
