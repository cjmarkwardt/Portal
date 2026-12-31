namespace Markwardt.Portal.Modules;

/// <summary>
/// What the portal asks of an enabled module. A module registers one as a singleton keyed by its identifier; every member does nothing unless overridden.
/// </summary>
public interface IPortalModuleHooks
{
    /// <summary>Called before maintenance starts, to pause work so that nothing writes to the module's data.</summary>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once paused.</returns>
    Task EnterMaintenance(CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>Gets what deleting an account would leave behind that its owner should be told of, such as suites left without an owner.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Sentences to show before deleting.</returns>
    Task<IReadOnlyList<string>> DeletionWarnings(string userId, CancellationToken cancellation = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>Removes what belongs to a deleted account, and, when asked, what it wrote. Also called again after a restore.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="withContent">Whether what the account wrote goes too.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once removed.</returns>
    Task DeleteAccount(string userId, bool withContent, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>Stops what a disabled account's work and plans do, or lets them go on again.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="disabled">Whether it is now disabled.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once done.</returns>
    Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>
    /// Ends what lets a computer or browser act for an account apart from its sign-ins, such as a registered runner. Called
    /// when the owner of an address takes back an account that was never confirmed to be theirs.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once ended.</returns>
    Task ForgetDevices(string userId, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>Writes what the module holds about an account into the Download My Data zip.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="export">The zip.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once written.</returns>
    Task Export(string userId, IPortalExport export, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>Writes what the module keeps apart from its large data into a portal backup.</summary>
    /// <param name="folder">The module's folder in the backup, which exists and is empty.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once written.</returns>
    Task Backup(string folder, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>Takes back what <see cref="Backup" /> wrote. Called while in maintenance; the module's background work is started anew when maintenance ends.</summary>
    /// <param name="folder">The module's folder in the backup.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once restored.</returns>
    Task Restore(string folder, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>Called once the version now running is staying, after an update can no longer be undone.</summary>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once done.</returns>
    Task Settled(CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <summary>Lists what of the module's data a portal admin can assign to a Space item by item.</summary>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>The items.</returns>
    Task<IReadOnlyList<PortalDataItem>> DataItems(CancellationToken cancellation = default)
        => Task.FromResult<IReadOnlyList<PortalDataItem>>([]);
}
