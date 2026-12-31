namespace Markwardt.Portal;

/// <summary>
/// Turning maintenance on and off, with what that means for the modules.
/// </summary>
internal interface IMaintenanceControl
{
    /// <summary>Closes the portal and brings every module to rest; where it is already on, changes the message.</summary>
    Task Enter(string message);

    /// <summary>Opens the portal and starts the modules as usual.</summary>
    /// <exception cref="PortalException">Data is being moved or restored.</exception>
    Task Leave();
}

/// <inheritdoc />
internal sealed class MaintenanceControl(IMaintenance maintenance, IStorageGate gate, IModuleHost modules, IAppManager apps, IUserStore users) : IMaintenanceControl
{
    /// <inheritdoc />
    public async Task Enter(string message)
    {
        using IDisposable turn = Turn("turning maintenance on");
        bool was = maintenance.IsOn;

        // None of this is given up when the admin's browser goes away.
        await maintenance.Close(message, CancellationToken.None);
        if (was)
        {
            return;
        }

        // Told while they still run, so that they can pause what they do.
        await modules.EnterMaintenance(CancellationToken.None);
        maintenance.Hold();

        // Started anew, idle: nothing of before is left running, and their files are let go.
        await apps.Reload(CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task Leave()
    {
        using IDisposable turn = Turn("turning maintenance off");
        if (!maintenance.IsClosed)
        {
            return;
        }

        await maintenance.Open(CancellationToken.None);
        await apps.Reload(CancellationToken.None);

        // What happened to accounts meanwhile; deleted ones are caught up with as each module starts.
        foreach (User user in (await users.List(CancellationToken.None)).Where(user => user.IsDisabled))
        {
            await modules.SetDisabled(user.Id, true, CancellationToken.None);
        }
    }

    private IDisposable Turn(string what)
        => gate.TryEnter(what) ?? throw new PortalException($"The portal is busy {gate.Busy}. Try again once that is done.");
}
