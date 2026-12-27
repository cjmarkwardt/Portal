namespace Markwardt.Portal.Api;

/// <summary>
/// The users and what adding one needs.
/// </summary>
public sealed record UsersView
{
    /// <summary>Gets the users.</summary>
    public required IReadOnlyList<UserRow> Users { get; init; }

    /// <summary>Gets the roles.</summary>
    public required IReadOnlyList<RoleView> Roles { get; init; }

    /// <summary>Gets who may sign up.</summary>
    public required SignUpView SignUp { get; init; }
}
