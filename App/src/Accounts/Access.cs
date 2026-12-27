namespace Markwardt.Portal;

/// <summary>
/// What one user's roles let them do.
/// </summary>
internal sealed record Access
{
    /// <summary>Gets the names of the roles.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>Gets a value indicating whether the user is an administrator.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>Gets what the roles grant together.</summary>
    public IReadOnlyCollection<Grant> Grants { get; init; } = [];

    /// <summary>Tells whether the user may open an app: an open one is for every signed-in user.</summary>
    public bool CanOpen(PortalManifest manifest)
        => manifest.Open || IsAdmin || Grants.Contains(new Grant(manifest.Id, Grant.Access));

    /// <summary>Lists the permissions of an app the user has; an administrator has all it offers.</summary>
    public IReadOnlyList<string> Permissions(PortalManifest manifest)
        => [.. manifest.Permissions.Select(permission => permission.Id).Where(permission => IsAdmin || Grants.Contains(new Grant(manifest.Id, permission)))];

    /// <summary>Describes the user to an app.</summary>
    public PortalUser Describe(User user, PortalManifest manifest)
        => new() { Id = user.Id, Email = user.Email, Name = user.Name, IsVerified = user.IsVerified, Roles = Roles, IsAdmin = IsAdmin, Permissions = Permissions(manifest) };
}
