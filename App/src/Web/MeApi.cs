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
    PortalInstallation installation,
    ISpaces spaces,
    PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/viewer", (Delegate)Me);
        endpoints.MapGet("/_portal/boot", (Delegate)Boot);
    }

    private BootView Boot(HttpContext context)
        => new()
        {
            Domain = config.Domain,
            PortalUrl = config.PortalUrl,
            Version = installation.Version,
            Module = context.Connection.LocalPort != config.LocalPort && context.Items[PortalSite.Module] is AppRecord app ? app.Id : null,
            Notice = maintenance.IsClosed ? maintenance.Notice : null,
        };

    private async Task<MeView> Me(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        Viewer? viewer = Viewer.Of(context);
        bool local = viewer is { User: null };
        bool admin = viewer?.Access.IsAdmin == true;
        IReadOnlyList<AppRecord> all = await apps.List(cancellation);
        // Only without mail does an account wait for an administrator, which the Users tab then marks.
        bool unmailed = admin && (await signUp.Settings(cancellation)).ConfirmsEmail && await mail.Settings(cancellation) is null;
        User? user = viewer?.User;
        AppRecord? module = context.Connection.LocalPort != config.LocalPort ? context.Items[PortalSite.Module] as AppRecord : null;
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
            Waiting = unmailed ? (int)await users.CountUnconfirmed(cancellation) : 0,
            Reports = admin ? await reports.Count(cancellation) : 0,
            UpdateWaiting = admin && (updater.Queued is not null || (updater.CanUpdate && ReleaseVersion.IsNewer(await updater.Latest(cancellation), updater.Version))),
            MinimumPassword = passwords.MinimumLength,
            InMaintenance = maintenance.IsClosed,
            StorageWarning = admin && (await backups.Problem(cancellation) is not null || spaces.All.Any(space => !spaces.IsReachable(space))),
            Module = module?.Manifest.Name,
            MayOpen = module is null || module.Manifest.Open || viewer?.Access.CanOpen(module.Manifest) == true,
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
