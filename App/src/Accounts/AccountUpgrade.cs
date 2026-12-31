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
internal sealed class AccountUpgrade(IUserStore users) : IAccountUpgrade
{
    /// <inheritdoc />
    public Task Prepare(CancellationToken cancellation = default)
        => users.IndexNames(cancellation);

    /// <inheritdoc />
    public Task Settle(CancellationToken cancellation = default)
        => users.AdmitWaiting(cancellation);
}
