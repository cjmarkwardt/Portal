namespace Markwardt.Portal;

/// <summary>
/// Brings the accounts of an earlier portal to what this one expects. Only what the earlier one does not see is done
/// before the update is confirmed, since it may run again on the same database.
/// </summary>
internal interface IAccountUpgrade
{
    /// <summary>Does what has to be done before anything is served.</summary>
    Task Prepare(CancellationToken cancellation = default);

    /// <summary>Does what waits until the version running is staying.</summary>
    Task Settle(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AccountUpgrade(IUserStore users, IRoleStore roles, IModuleCatalog catalog, ISettingsStore settings) : IAccountUpgrade
{
    private readonly string setting = "upgrade.roles";

    /// <inheritdoc />
    public async Task Prepare(CancellationToken cancellation = default)
    {
        await users.IndexNames(cancellation);
        if (await settings.Get(setting, cancellation) is null)
        {
            await roles.Upgrade([.. catalog.Modules.Select(module => module.Manifest)], cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Settle(CancellationToken cancellation = default)
    {
        await users.AdmitWaiting(cancellation);
        await settings.Set(setting, "done", cancellation);
    }
}
