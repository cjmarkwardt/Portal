namespace Markwardt.Portal;

/// <summary>
/// What administrators are told of what waits for them.
/// </summary>
internal interface IAdminNotices
{
    /// <summary>Tells that a new account waits to be approved.</summary>
    Task AccountWaits(User account, CancellationToken cancellation = default);

    /// <summary>Tells that a message was reported.</summary>
    /// <param name="report">The report.</param>
    /// <param name="reporterId">Who reported it, who is not told.</param>
    /// <param name="cancellation">Cancels the request.</param>
    Task MessageReported(long report, string reporterId, CancellationToken cancellation = default);

    /// <summary>
    /// Looks at what lasts until someone deals with it (updates, storage and backups), tells of what is new and takes
    /// back what is over.
    /// </summary>
    Task Check(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AdminNotices(
    INotices notices,
    INoticeStore store,
    IRoleStore roles,
    IPortalUpdater updater,
    ISpaces spaces,
    IDrives drives,
    IPortalBackups backups) : IAdminNotices
{
    private readonly string update = "update";

    private readonly string backup = "backup";

    private readonly string space = "space:";

    private readonly SemaphoreSlim checking = new(1, 1);

    /// <inheritdoc />
    public async Task AccountWaits(User account, CancellationToken cancellation = default)
        => await Tell(
            new()
            {
                Kind = NoticeKinds.Accounts,
                Thing = $"account:{account.Id}",
                Title = "Account Waiting For Approval",
                Text = $"{account.Name} ({account.Email})",
                Path = $"?dialog=admin&at=users%2F{account.Id}",
                Names = [account.Id],
            },
            cancellation: cancellation);

    /// <inheritdoc />
    public async Task MessageReported(long report, string reporterId, CancellationToken cancellation = default)
        => await Tell(
            new() { Kind = NoticeKinds.Reports, Thing = $"report:{report}", Title = "Reported Message", Text = "A message was reported.", Path = "?dialog=admin&at=users" },
            except: reporterId,
            cancellation: cancellation);

    /// <inheritdoc />
    public async Task Check(CancellationToken cancellation = default)
    {
        await checking.WaitAsync(cancellation);
        try
        {
            string? latest = await updater.Latest(cancellation);
            await Stand(
                update,
                updater.CanUpdate && ReleaseVersion.IsNewer(latest, updater.Version)
                    ? new() { Kind = NoticeKinds.Updates, Thing = update, Title = "Update Available", Text = $"Version {latest} can be installed.", Path = "?dialog=admin&at=settings" }
                    : null,
                cancellation);
            await Stand(
                backup,
                await backups.Failure(cancellation) is { } failure
                    ? new() { Kind = NoticeKinds.Backups, Thing = backup, Title = "Portal Backup Failed", Text = failure, Path = "?dialog=admin&at=storage" }
                    : null,
                cancellation);

            HashSet<string> gone = [.. await store.Things(NoticeKinds.Portal, NoticeKinds.Storage, cancellation)];
            foreach (Space one in spaces.All)
            {
                string thing = $"{space}{one.Id}";
                gone.Remove(thing);
                string? problem = !spaces.IsReachable(one) ? $"The Space {one.Name} cannot be reached."
                    : drives.Free(one.Path) < spaces.Minimum * 1024L * 1024 * 1024 ? $"The Space {one.Name} has less than {spaces.Minimum} GB free."
                    : null;
                await Stand(thing, problem is null ? null : new() { Kind = NoticeKinds.Storage, Thing = thing, Title = "Storage Warning", Text = problem, Path = "?dialog=admin&at=storage" }, cancellation);
            }

            // Those of Spaces that were removed.
            foreach (string thing in gone)
            {
                await store.Withdraw(NoticeKinds.Portal, thing, cancellation: cancellation);
            }
        }
        finally
        {
            checking.Release();
        }
    }

    private async Task Stand(string thing, PortalNotice? notice, CancellationToken cancellation)
    {
        if (notice is null)
        {
            await store.Withdraw(NoticeKinds.Portal, thing, cancellation: cancellation);
            return;
        }

        await Tell(notice, true, cancellation: cancellation);
    }

    private async Task Tell(PortalNotice notice, bool isStanding = false, string? except = null, CancellationToken cancellation = default)
        => await notices.Send(
            NoticeKinds.Portal,
            notice,
            [.. (await roles.All(cancellation)).Where(account => account.Contains(HeldRole.Admin) && account.Key != except).Select(account => account.Key)],
            isStanding,
            cancellation);
}
