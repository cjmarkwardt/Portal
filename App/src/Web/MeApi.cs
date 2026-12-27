namespace Markwardt.Portal;

/// <summary>
/// Who is looking at the web app.
/// </summary>
internal sealed class MeApi(IAppStore apps, IJoinService joins, IUserStore users, IPasswords passwords, PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/api/me", (Delegate)Me);

    private async Task<MeView> Me(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        Viewer? viewer = Viewer.Of(context);
        bool local = viewer is { User: null };
        List<ModuleLink> modules = viewer is null
            ? []
            : [.. (await apps.List(cancellation))
                .Where(app => viewer.Access.CanOpen(app.Manifest))
                .Select(app => new ModuleLink
                {
                    Name = app.Manifest.Name,
                    Description = app.Manifest.Description,

                    // An open module lets a visitor in, so whoever comes from here says that they are signed in.
                    Url = app.Manifest.Open ? $"{config.Url(app.Subdomain)}{PortalProtocol.ReservedPath}/signin?return=%2F" : $"{config.Url(app.Subdomain)}/",
                })];
        return new MeView
        {
            SignedIn = viewer?.User is not null,
            Local = local,
            Email = viewer?.User?.Email ?? string.Empty,
            Name = viewer?.User?.Name ?? string.Empty,
            IsVerified = viewer?.User?.IsVerified == true,
            IsAdmin = viewer?.Access.IsAdmin == true,
            Roles = [.. viewer?.Access.Roles ?? []],
            SignUpOpen = (await joins.Settings(cancellation)).IsOpen,
            Modules = modules,
            Waiting = viewer?.Access.IsAdmin == true ? (int)await users.CountWaiting(cancellation) : 0,
            MinimumPassword = passwords.MinimumLength,
        };
    }
}
