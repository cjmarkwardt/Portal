namespace Markwardt.Portal.Modules;

/// <summary>
/// The services the portal offers an app. Registered by <c>AddPortal</c>.
/// </summary>
public interface IPortal
{
    /// <summary>Gets the directory of portal users.</summary>
    IPortalUsers Users { get; }

    /// <summary>Gets the folder for the app's data, which updates never replace.</summary>
    string DataFolder { get; }

    /// <summary>Gets the invite links of this module.</summary>
    IPortalInvites Invites { get; }

    /// <summary>
    /// Gets the path of the Unix socket the module's worker listens on, or <see langword="null" /> when the module
    /// has none.
    /// </summary>
    string? WorkerSocket { get; }

    /// <summary>Gets where the module keeps its large data.</summary>
    IPortalSpaces Spaces { get; }

    /// <summary>Gets the portal's sign-ins.</summary>
    IPortalSessions Sessions { get; }

    /// <summary>Gets what turns IP addresses into the hashes they are kept as.</summary>
    IPortalAddresses Addresses { get; }

    /// <summary>Gets whether the portal is in maintenance: the module is closed and does no background work and writes nothing.</summary>
    bool InMaintenance { get; }

    /// <summary>Gets whether the version running is staying. Until then nothing may be deleted that the version before needs.</summary>
    bool IsSettled { get; }

    /// <summary>
    /// Looks up the app's own name and addresses.
    /// </summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The details.</returns>
    Task<PortalAppDetails> App(CancellationToken cancellation = default);
}
