namespace Markwardt.Portal.Dev;

/// <summary>Requests about backups, which only portal admins may make.</summary>
/// <param name="backups">The backups.</param>
internal sealed class BackupHandlers(IBackups backups) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<GetBackups, BackupsView>(async (_, caller, cancellation) =>
        {
            RequireAdmin(caller);
            return await backups.View(cancellation);
        });
        rpc.Add<SetBackupHours, Done>(async (request, caller, cancellation) =>
        {
            RequireAdmin(caller);
            await backups.SetHours(request.Hours, cancellation);
            return new Done();
        });
        rpc.Add<SetBackupLeftOut, Done>(async (request, caller, cancellation) =>
        {
            RequireAdmin(caller);
            await backups.SetLeftOut(request.SuiteId, request.IsLeftOut, cancellation);
            return new Done();
        });
        rpc.Add<BackupNow, Done>(async (request, caller, cancellation) =>
        {
            RequireAdmin(caller);
            return await backups.Make(request.SuiteId, cancellation) is { } error ? throw new DevException($"The backup failed: {error}") : new Done();
        });
        rpc.Add<RestoreSuiteBackup, Done>(async (request, caller, cancellation) =>
        {
            RequireAdmin(caller);
            await backups.Restore(request.SuiteId, request.Backup, cancellation);
            return new Done();
        });
    }

    private void RequireAdmin(Caller caller)
    {
        if (!caller.Require().IsAdmin)
        {
            throw DevException.Forbidden("Only portal admins manage backups.");
        }
    }
}
