namespace Markwardt.Portal;

/// <summary>
/// Maintenance mode, Spaces and what is in them, and the portal's backups.
/// </summary>
internal sealed class StorageAdminApi(
    ISpaces spaces,
    ISpaceMover mover,
    IDrives drives,
    IFileTree tree,
    IPortalBackups backups,
    IMaintenance maintenance,
    IMaintenanceControl control,
    IStorageGate gate,
    IModuleHost modules,
    IAppStore apps,
    IRestart restart, IAdminNotices admins) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/admin/storage", (Delegate)Show);
        endpoints.MapPost("/_portal/admin/storage/spaces", Add);
        endpoints.MapPost("/_portal/admin/storage/spaces/{id}/remove", Remove);
        endpoints.MapPost("/_portal/admin/storage/assign", Assign);
        endpoints.MapPost("/_portal/admin/storage/minimum", SetMinimum);
        endpoints.MapPost("/_portal/admin/storage/backup", (Delegate)Backup);
        endpoints.MapPost("/_portal/admin/storage/restore", Restore);
        endpoints.MapPost("/_portal/admin/maintenance", Maintain);
    }

    private async Task<StorageView> Show(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        List<AssignmentRow> rows = [.. spaces.Groups.Select(Describe)];
        foreach (AppRecord app in await apps.List(cancellation))
        {
            List<PortalDataItem> items = [];
            await modules.Ask(app.Id, "Listing data", async hooks => items.AddRange(await hooks.DataItems(cancellation)));
            foreach (PortalDataItem item in items)
            {
                rows.Add(Describe(app, item, "Data", item.Groups));
                if (item.BackupGroup is { } group)
                {
                    rows.Add(Describe(app, item, "Backups", [group]));
                }
            }
        }

        return new StorageView
        {
            Spaces = [.. spaces.All.Select(space => Describe(space, rows))],
            Assignments = rows,
            Backups = [.. (await backups.List(cancellation)).Select(backup => new BackupRow { Name = backup.Name, Time = backup.Manifest.Time, Version = backup.Manifest.Version, IsBeforeRestore = backup.Manifest.IsBeforeRestore })],
            HasBackupSpace = spaces.Of(new SpaceKey(PortalData.App, PortalData.Backups)) is not null,
            LastBackup = await backups.Made(cancellation),
            BackupProblem = await backups.Problem(cancellation),
            MinimumGigabytes = spaces.Minimum,
            InMaintenance = maintenance.IsOn,
            IsMoving = mover.IsMoving,
            MoveProblem = mover.IsMoving ? null : await mover.Failure(cancellation),
        };
    }

    private async Task<IResult> Add(SpaceRequest request, CancellationToken cancellation)
    {
        Idle();
        return await spaces.Add(request.Name, request.Path, cancellation) is { } commands
            ? Results.Json(new Reply { Message = "The portal cannot write to that folder. Run these on the computer, then save again.", IsError = true, Link = commands })
            : Replies.Done("Space added.");
    }

    private async Task<IResult> Remove(string id, CancellationToken cancellation)
    {
        Idle();
        await spaces.Remove(id, cancellation);
        await admins.Check(cancellation);
        return Replies.Done("Space removed.");
    }

    private async Task<IResult> Assign(AssignRequest request, CancellationToken cancellation)
    {
        if (await mover.Assign(request.Module, request.Groups, request.Item, request.Space, cancellation))
        {
            return Replies.Done("Moving the data.");
        }

        // Backups given a Space are made right away.
        if (request.Module == PortalData.App && request.Groups.Contains(PortalData.Backups))
        {
            await backups.MakeDue(CancellationToken.None);
            await admins.Check(CancellationToken.None);
        }

        return Replies.Done("Saved.");
    }

    private async Task<IResult> SetMinimum(MinimumRequest request, CancellationToken cancellation)
    {
        await spaces.SetMinimum(request.Gigabytes, cancellation);
        await admins.Check(cancellation);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> Backup(HttpContext context)
    {
        string? error = await backups.Make(context.RequestAborted);
        await admins.Check(context.RequestAborted);
        return error is null ? Replies.Done("Backed up.") : Replies.Refused(error);
    }

    private async Task<IResult> Restore(HttpContext context, RestoreRequest request)
    {
        IReadOnlyList<string> failed = await backups.Restore(request.Backup, context.RequestAborted);
        context.Response.OnCompleted(() =>
        {
            restart.Request();
            return Task.CompletedTask;
        });
        return Replies.Done(failed.Count == 0
            ? "Restored. The portal is restarting."
            : $"Restored, except for {string.Join(", ", failed)}: see its log and restore again. The portal is restarting.");
    }

    private async Task<IResult> Maintain(MaintenanceRequest request)
    {
        if (request.On)
        {
            await control.Enter(request.Message);
            return Replies.Done("Maintenance mode is on.");
        }

        await control.Leave();
        return Replies.Done("Maintenance mode is off.");
    }

    private void Idle()
    {
        if (gate.Busy is { } busy)
        {
            throw new PortalException($"The portal is busy {busy}. Try again once that is done.");
        }
    }

    private AssignmentRow Describe(DataGroup group)
    {
        SpaceKey key = new(group.App, group.Id);
        Space? space = spaces.Of(key);
        return new AssignmentRow
        {
            Module = group.App,
            ModuleName = group.AppName,
            Name = group.Name,
            Groups = [group.Id],
            Choice = space?.Id ?? string.Empty,
            SpaceName = space?.Name,
            IsOptional = group.IsOptional,
            Warning = spaces.Warning(key),
        };
    }

    private AssignmentRow Describe(AppRecord app, PortalDataItem item, string kind, IReadOnlyList<string> groups)
    {
        SpaceKey key = new(app.Id, groups[0], item.Id);
        Space? space = spaces.Of(key);
        return new AssignmentRow
        {
            Module = app.Id,
            ModuleName = app.Manifest.Name,
            Item = item.Id,
            ItemName = item.Name,
            Name = kind,
            Groups = groups,
            Choice = spaces.Choice(key) ?? string.Empty,
            SpaceName = space?.Name,
            Warning = spaces.Warning(key),
        };
    }

    private SpaceRow Describe(Space space, IReadOnlyList<AssignmentRow> rows)
    {
        bool reachable = spaces.IsReachable(space);
        List<string> assigned =
        [
            .. rows.Where(row => row.Item.Length == 0 && row.Choice == space.Id).Select(row => $"{row.ModuleName}: {row.Name}"),
            .. rows.Where(row => row.Item.Length > 0 && row.Choice == space.Id).Select(row => $"{row.ModuleName}: {row.ItemName} ({row.Name})"),
        ];
        List<string> kept = !reachable ? [] :
        [
            .. spaces.Groups.Where(group => tree.HasFiles(spaces.GroupFolder(space, group.App, group.Id))).Select(group => $"{group.AppName}: {group.Name}"),
        ];
        long? free = reachable ? drives.Free(space.Path) : null;
        return new SpaceRow
        {
            Id = space.Id,
            Name = space.Name,
            Path = space.Path,
            IsReachable = reachable,
            Free = free,
            Size = reachable ? drives.Size(space.Path) : null,
            IsLow = free < spaces.Minimum * 1024L * 1024 * 1024,
            Assigned = assigned,
            Kept = kept,
            CanRemove = space.Id != PortalData.DefaultSpace && assigned.Count == 0 && kept.Count == 0,
        };
    }
}
