namespace Markwardt.Portal;

/// <summary>
/// Who is looking at the web app.
/// </summary>
internal sealed class MeApi(
    IAppStore apps,
    IUserStore users,
    ISignUpPolicy signUp,
    IMailService mail,
    IPortalUpdater updater,
    IPasswords passwords,
    IReportService reports,
    IMaintenance maintenance,
    IPortalBackups backups,
    ISpaces spaces,
    PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/api/me", (Delegate)Me);

    private async Task<MeView> Me(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        Viewer? viewer = Viewer.Of(context);
        bool local = viewer is { User: null };
        bool admin = viewer?.Access.IsAdmin == true;
        IReadOnlyList<AppRecord> all = await apps.List(cancellation);
        List<ModuleLink> modules = viewer is null || maintenance.IsClosed
            ? []
            : [.. all
                .Where(app => app.IsEnabled && viewer.Access.CanOpen(app.Manifest))
                .Select(app => new ModuleLink
                {
                    Name = app.Manifest.Name,
                    Description = app.Manifest.Description,

                    // An open module lets a visitor in, so whoever comes from here says that they are signed in.
                    Url = app.Manifest.Open ? $"{config.Url(app.Subdomain)}{PortalProtocol.ReservedPath}/signin?return=%2F" : $"{config.Url(app.Subdomain)}/",
                })];

        // Without mail nothing but the mark on the Users tab tells of an account that waits.
        bool unmailed = admin && (await signUp.Settings(cancellation)).ConfirmsEmail && await mail.Settings(cancellation) is null;
        User? user = viewer?.User;
        return new MeView
        {
            SignedIn = user is not null,
            Local = local,
            Id = user?.Id ?? string.Empty,
            Email = user?.Email ?? string.Empty,
            Name = user?.Name ?? string.Empty,
            Avatar = user?.AvatarVersion,
            NeedsName = user is not null && (user.Name.Length == 0 || await users.IsNameShared(user.Id, cancellation)),
            IsVerified = user?.IsVerified == true,
            IsAdmin = admin,
            Roles = user is null ? [] : Roles(viewer!.Access, all),
            Modules = modules,
            Waiting = unmailed ? (int)await users.CountUnconfirmed(cancellation) : 0,
            Reports = admin ? await reports.Count(cancellation) : 0,
            UpdateWaiting = admin && (updater.Queued is not null || (updater.CanUpdate && ReleaseVersion.IsNewer(await updater.Latest(cancellation), updater.Version))),
            MinimumPassword = passwords.MinimumLength,
            InMaintenance = maintenance.IsClosed,
            StorageWarning = admin && (await backups.Problem(cancellation) is not null || spaces.All.Any(space => !spaces.IsReachable(space))),
        };
    }

    private IReadOnlyList<string> Roles(Access access, IReadOnlyList<AppRecord> all)
        =>
        [
            .. access.IsAdmin ? ["Admin"] : Array.Empty<string>(),
            .. access.Held.Contains(HeldRole.Verifier) ? ["Verifier"] : Array.Empty<string>(),
            .. all.SelectMany(app => access.RolesIn(app.Manifest).Select(role => $"{app.Manifest.Name}: {role.Name}")),
        ];
}
