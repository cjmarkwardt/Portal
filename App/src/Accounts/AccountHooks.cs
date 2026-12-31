namespace Markwardt.Portal;

/// <summary>
/// Those who hear of what happens to accounts and hold things of theirs: the running modules.
/// </summary>
internal interface IAccountHooks
{
    /// <summary>Tells that an account was disabled or enabled.</summary>
    Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default);

    /// <summary>Gets what deleting an account would leave behind that its owner should be told of.</summary>
    Task<IReadOnlyList<string>> DeletionWarnings(string userId, CancellationToken cancellation = default);

    /// <summary>Ends what lets computers act for an account apart from its sign-ins.</summary>
    Task ForgetDevices(string userId, CancellationToken cancellation = default);

    /// <summary>
    /// Has every running module remove what it has of the deleted accounts it has not heard of. One that is not running
    /// does so when it next starts.
    /// </summary>
    Task CatchUp(CancellationToken cancellation = default);

    /// <summary>Has every running module write what it holds about an account into the Download My Data zip.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="export">Gives the place in the zip of a module, by its identifier, which holds that module's run.</param>
    /// <param name="cancellation">Cancels the export.</param>
    /// <returns>Once written.</returns>
    Task Export(string userId, Func<string, Func<IPortalExport, Task>, Task> export, CancellationToken cancellation = default);
}

/// <summary>
/// For a command on the machine, which runs no modules.
/// </summary>
internal sealed class NoAccountHooks : IAccountHooks
{
    /// <inheritdoc />
    public Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> DeletionWarnings(string userId, CancellationToken cancellation = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <inheritdoc />
    public Task ForgetDevices(string userId, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task CatchUp(CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task Export(string userId, Func<string, Func<IPortalExport, Task>, Task> export, CancellationToken cancellation = default)
        => Task.CompletedTask;
}
