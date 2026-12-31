namespace Markwardt.Portal.Modules;

/// <summary>
/// A user of the portal, seen from one app. It can be a parameter of a minimal API handler.
/// </summary>
public sealed record PortalUser
{
    /// <summary>Gets the permanent identifier, which is what an app should store.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the email address, which can change.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the user's name, which is empty when they have given none.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether a portal administrator confirmed the account is who it says.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets the version of the uploaded avatar, or <see langword="null" /> when the account shows its initials.</summary>
    public string? AvatarVersion { get; init; }

    /// <summary>Gets whether an admin has disabled the account. It is still shown by its name.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets the names of the user's roles.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>Gets the permissions of this app the user's roles grant.</summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];

    /// <summary>Gets a value indicating whether the user is an administrator, who passes every check.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>
    /// Supplies the signed-in user to a minimal API handler.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The user, or <see langword="null" /> for a visitor.</returns>
    public static ValueTask<PortalUser?> BindAsync(HttpContext context)
        => ValueTask.FromResult(context.PortalUser);

    /// <summary>
    /// Tells whether the user has a permission of this app.
    /// </summary>
    /// <param name="permission">The identifier of the permission in the manifest.</param>
    /// <returns>Whether the user has it.</returns>
    public bool Can(string permission)
        => IsAdmin || Permissions.Contains(permission, StringComparer.Ordinal);
}
