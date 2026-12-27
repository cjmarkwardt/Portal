namespace Markwardt.Portal;

/// <summary>
/// What an administrator does with roles and what they grant.
/// </summary>
internal sealed class RoleAdminApi(IAccountService accounts, IRoleStore roles, IAppStore apps) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/roles", List);
        endpoints.MapPost("/api/admin/roles", Add);
        endpoints.MapGet("/api/admin/roles/{id:long}", Show);
        endpoints.MapPost("/api/admin/roles/{id:long}/name", Rename);
        endpoints.MapPost("/api/admin/roles/{id:long}/grants", SetGrants);
        endpoints.MapPost("/api/admin/roles/{id:long}/delete", Delete);
    }

    private async Task<IReadOnlyList<RoleView>> List(CancellationToken cancellation)
        => [.. (await roles.List(cancellation)).Select(role => new RoleView { Id = role.Id, Name = role.Name, IsAdmin = role.IsAdmin })];

    private async Task<IResult> Add(NameRequest request, CancellationToken cancellation)
    {
        await accounts.AddRole(request.Name, cancellation);
        return Replies.Done("Role added.");
    }

    private async Task<IResult> Show(long id, CancellationToken cancellation)
    {
        if ((await roles.List(cancellation)).FirstOrDefault(role => role.Id == id && !role.IsAdmin) is not { } role)
        {
            return Replies.Refused("That role cannot be edited.", StatusCodes.Status404NotFound);
        }

        HashSet<Grant> granted = [.. await roles.Grants(id, cancellation)];
        PermissionView Permission(string app, string permission, string name, string description) => new()
        {
            Id = permission,
            Name = name,
            Description = description,
            Granted = granted.Contains(new Grant(app, permission)),
        };
        return Results.Json(new RoleDetail
        {
            Id = role.Id,
            Name = role.Name,
            Modules =
            [
                .. (await apps.List(cancellation)).Select(app => new RoleModule
                {
                    Id = app.Id,
                    Name = app.Manifest.Name,
                    Permissions =
                    [
                        Permission(app.Id, Grant.Access, "Access", string.Empty),
                        .. app.Manifest.Permissions.Select(permission => Permission(app.Id, permission.Id, permission.Name, permission.Description)),
                    ],
                }),
            ],
        });
    }

    private async Task<IResult> Rename(long id, NameRequest request, CancellationToken cancellation)
    {
        await accounts.RenameRole(id, request.Name, cancellation);
        return Replies.Done("Renamed.");
    }

    private async Task<IResult> SetGrants(long id, GrantsRequest request, CancellationToken cancellation)
    {
        await accounts.SetGrants(id, [.. request.Grants.Select(grant => new Grant(grant.Module, grant.Permission))], cancellation);
        return Replies.Done("Permissions saved.");
    }

    private async Task<IResult> Delete(long id, CancellationToken cancellation)
    {
        await accounts.DeleteRole(id, cancellation);
        return Replies.Done("Deleted.", url: "/admin/roles");
    }
}
