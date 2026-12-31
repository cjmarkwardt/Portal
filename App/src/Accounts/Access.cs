namespace Markwardt.Portal;

/// <summary>
/// What one user's roles let them do.
/// </summary>
internal sealed record Access
{
    /// <summary>Gets the roles held.</summary>
    public IReadOnlyCollection<HeldRole> Held { get; init; } = [];

    /// <summary>Gets a value indicating whether the user is an administrator, who passes every check.</summary>
    public bool IsAdmin => Held.Contains(HeldRole.Admin);

    /// <summary>Gets a value indicating whether the user may give and remove checkmarks.</summary>
    public bool CanVerify => IsAdmin || Held.Contains(HeldRole.Verifier);

    /// <summary>Lists the roles of a module the user holds.</summary>
    public IReadOnlyList<ManifestRole> RolesIn(PortalManifest manifest)
        => [.. manifest.OfferedRoles.Where(role => Held.Contains(new HeldRole(manifest.Id, role.Id)))];

    /// <summary>Tells whether the user may open a module: an open one is for everyone, any other for those with one of its roles.</summary>
    public bool CanOpen(PortalManifest manifest)
        => manifest.Open || IsAdmin || RolesIn(manifest).Count > 0;

    /// <summary>Lists the permissions of a module the user has; an administrator has all it offers.</summary>
    public IReadOnlyList<string> Permissions(PortalManifest manifest)
    {
        IReadOnlyList<ManifestRole> roles = RolesIn(manifest);
        return [.. manifest.Permissions.Select(permission => permission.Id).Where(permission => IsAdmin || roles.Any(role => role.Permissions.Contains(permission)))];
    }

    /// <summary>Lists the names of the roles that matter to a module: the portal's own and the module's.</summary>
    public IReadOnlyList<string> RoleNames(PortalManifest manifest)
        =>
        [
            .. IsAdmin ? ["Admin"] : Array.Empty<string>(),
            .. Held.Contains(HeldRole.Verifier) ? ["Verifier"] : Array.Empty<string>(),
            .. RolesIn(manifest).Select(role => role.Name),
        ];

    /// <summary>Describes the user to a module. One who cannot sign in has no roles or permissions.</summary>
    public PortalUser Describe(User user, PortalManifest manifest)
        => new()
        {
            Id = user.Id,
            Email = user.Email,
            Name = user.Name,
            IsVerified = user.IsVerified,
            IsDisabled = user.IsDisabled,
            AvatarVersion = user.AvatarVersion,
            Roles = user.IsActive ? RoleNames(manifest) : [],
            IsAdmin = user.IsActive && IsAdmin,
            Permissions = user.IsActive ? Permissions(manifest) : [],
        };
}
