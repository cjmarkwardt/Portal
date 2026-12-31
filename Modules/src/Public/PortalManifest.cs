namespace Markwardt.Portal.Modules;

/// <summary>
/// What a module tells the portal about itself.
/// </summary>
public sealed partial record PortalManifest
{
    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,39}\z")]
    private static partial Regex Identifier();

    /// <summary>Gets the permanent identifier of the app: lowercase letters, digits and hyphens, starting with a letter.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name shown to users.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a short description shown to users.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets the paths anyone may open without signing in: exact paths, or prefixes ending in <c>/*</c>.</summary>
    public IReadOnlyList<string> PublicPaths { get; init; } = [];

    /// <summary>Gets the permissions roles can grant.</summary>
    public IReadOnlyList<ManifestPermission> Permissions { get; init; } = [];

    /// <summary>Gets the settings the administrator fills in.</summary>
    public IReadOnlyList<ManifestSetting> Settings { get; init; } = [];

    /// <summary>Gets the roles the module declares, which portal admins give to users.</summary>
    public IReadOnlyList<ManifestRole> Roles { get; init; } = [];

    /// <summary>Gets the kinds of large data the module keeps in Spaces.</summary>
    public IReadOnlyList<ManifestDataGroup> DataGroups { get; init; } = [];

    /// <summary>Gets the kinds of notices the module sends.</summary>
    public IReadOnlyList<ManifestNoticeKind> NoticeKinds { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether anyone may open the module: visitors are served without an identity and every
    /// signed-in user with one, without a role granting it. The module then checks everything itself. A visitor logs
    /// in with the dialog <c>?dialog=login</c>.
    /// </summary>
    public bool Open { get; init; }

    /// <summary>
    /// Gets the file name of the assembly of the module's worker, a program packed with the module that the portal
    /// runs as a service of its own, or <see langword="null" /> when there is none.
    /// </summary>
    public string? Worker { get; init; }

    /// <summary>
    /// Gets the ports on the viewer's own computer that the module's pages talk to, which the content security policy
    /// of the portal's web app then allows.
    /// </summary>
    public IReadOnlyList<int> LoopbackPorts { get; init; } = [];

    /// <summary>Checks that the manifest makes sense.</summary>
    /// <exception cref="FormatException">It does not.</exception>
    public void Validate()
    {
        if (Id is null || !Identifier().IsMatch(Id))
        {
            throw new FormatException("The id must be up to 40 lowercase letters, digits and hyphens, starting with a letter.");
        }

        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80)
        {
            throw new FormatException("The name is required and can have up to 80 characters.");
        }

        if (Description is null || PublicPaths is null || Permissions is null || Settings is null || Roles is null || DataGroups is null || NoticeKinds is null || LoopbackPorts is null)
        {
            throw new FormatException("Lists and the description cannot be null.");
        }

        if (PublicPaths.Any(path => path is null || !path.StartsWith('/') || (path.Contains('*') && (!path.EndsWith("/*", StringComparison.Ordinal) || path.IndexOf('*') != path.Length - 1))))
        {
            throw new FormatException("A public path starts with / and may only end with /*.");
        }

        if (Worker is not null && (!Worker.EndsWith(".dll", StringComparison.Ordinal) || Worker.IndexOfAny(['/', '\\', ' ', '"']) >= 0))
        {
            throw new FormatException("The worker is the file name of an assembly.");
        }

        if (LoopbackPorts.Any(port => port is < 1 or > 65535))
        {
            throw new FormatException("A port is between 1 and 65535.");
        }

        CheckIds("permission", Permissions.Select(permission => permission?.Id));
        CheckIds("setting", Settings.Select(setting => setting?.Id));
        CheckIds("role", Roles.Select(role => role?.Id));
        CheckIds("data group", DataGroups.Select(group => group?.Id));
        CheckIds("notice kind", NoticeKinds.Select(kind => kind?.Id));
        if (NoticeKinds.Any(kind => string.IsNullOrWhiteSpace(kind.Name)))
        {
            throw new FormatException("Every notice kind needs a name.");
        }

        HashSet<string> permissions = [.. Permissions.Select(permission => permission.Id)];
        if (Roles.Any(role => string.IsNullOrWhiteSpace(role.Name) || role.Permissions is null || role.Permissions.Any(permission => !permissions.Contains(permission))))
        {
            throw new FormatException("Every role needs a name and only declared permissions.");
        }

        if (DataGroups.Any(group => string.IsNullOrWhiteSpace(group.Name)))
        {
            throw new FormatException("Every data group needs a name.");
        }

        if (Permissions.Any(permission => permission.Id == "access"))
        {
            throw new FormatException("The permission id 'access' is reserved: every module has it.");
        }

        if (Permissions.Any(permission => string.IsNullOrWhiteSpace(permission.Name)) || Settings.Any(setting => string.IsNullOrWhiteSpace(setting.Name)))
        {
            throw new FormatException("Every permission and setting needs a name.");
        }
    }

    private void CheckIds(string kind, IEnumerable<string?> ids)
    {
        HashSet<string> seen = [];
        foreach (string? id in ids)
        {
            if (id is null || !Identifier().IsMatch(id) || !seen.Add(id))
            {
                throw new FormatException($"Each {kind} needs a unique id of lowercase letters, digits and hyphens.");
            }
        }
    }
}
