namespace Markwardt.Portal.Modules;

/// <summary>
/// The services the portal offers a module, each module having its own: take it with <c>[FromKeyedServices(id)]</c>.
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

    /// <summary>Gets the portal's notices.</summary>
    IPortalNotices Notices { get; }

    /// <summary>Gets what turns IP addresses into the hashes they are kept as.</summary>
    IPortalAddresses Addresses { get; }

    /// <summary>Gets whether the portal is in maintenance: the module is closed and does no background work and writes nothing.</summary>
    bool InMaintenance { get; }

    /// <summary>Gets whether the version running is staying. Until then nothing may be deleted that the version before needs.</summary>
    bool IsSettled { get; }

    /// <summary>
    /// Gets what is cancelled when the module is stopped: when it is disabled, when maintenance begins or ends and when
    /// the portal stops. Ask again after a start, as each run has its own.
    /// </summary>
    CancellationToken Stopping { get; }

    /// <summary>Gets a setting of the module as it is now, which is its default until a portal admin fills it in.</summary>
    /// <param name="id">The identifier of the setting in the manifest.</param>
    /// <returns>The value, which is empty for a setting the manifest does not have.</returns>
    string Setting(string id);

    /// <summary>
    /// Looks up the app's own name and addresses.
    /// </summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The details.</returns>
    Task<PortalAppDetails> App(CancellationToken cancellation = default);
}
